using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

/// <summary>
/// A construct with strict-mode early errors that its constructor checks only when its tokens were read as strict. A
/// function's own "use strict" directive is known after those tokens, so validation repeats the strict checks.
/// </summary>
internal interface IStrictValidatedSyntax
{
    void ValidateStrict();
}

internal static class SyntaxTreeValidation
{
    private sealed record PrivateScope(IReadOnlySet<string> Names, PrivateScope? Parent);
    private sealed record LabelScope(string Name, bool IsIteration, LabelScope? Parent);
    private readonly record struct Context(PrivateScope? Scope, bool DerivedClass = false,
        bool StaticMember = false, bool SuperCall = false, bool ForbidArguments = false, LabelScope? Labels = null,
        bool CanBreak = false, bool CanContinue = false, bool IsPattern = false, bool Strict = false);

    public static void Validate(TokenParseNode root, IReadOnlyCollection<string>? names, GrammarFlags grammar)
    {
        switch (root.Value)
        {
            case StatementListSyntax<IScriptStatementSyntax> script:
                DeclarationValidation.Validate(script.ToArray(), functionsAreLexical: false, allowDuplicateFunctions: false);
                break;
            case StatementListSyntax<IModuleItemSyntax> module:
                ValidateModule(module);
                break;
            case StatementListSyntax<IStatementSyntax> function:
                DeclarationValidation.Validate(function.ToArray(), functionsAreLexical: false, allowDuplicateFunctions: false);
                break;
        }
        PrivateScope? initial = names is null ? null : new PrivateScope(new HashSet<string>(names, StringComparer.Ordinal), null);
        Stack<(TokenParseNode Node, Context Context)> pending = new();
        pending.Push((root, new Context(initial, SuperCall: (grammar & GrammarFlags.SuperCall) != 0,
            ForbidArguments: (grammar & GrammarFlags.ForbidArguments) != 0,
            Strict: (grammar & GrammarFlags.Strict) != 0)));
        while (pending.TryPop(out var work))
        {
            Context context = ValidateNode(work.Node.Value, work.Context);
            for (int index = work.Node.Children.Count - 1; index >= 0; index--)
            {
                TokenParseNode child = work.Node.Children[index];
                pending.Push((child, ChildContext(work.Node.Value, child.Value, context)));
            }
        }
    }

    private static void ValidateModule(StatementListSyntax<IModuleItemSyntax> module)
    {
        IModuleItemSyntax[] items = module.ToArray();
        var declaredNames = DeclarationValidation.Validate(items, functionsAreLexical: true, allowDuplicateFunctions: false)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> exportedNames = new(StringComparer.Ordinal);
        foreach (ModuleExportSyntax export in items.OfType<ModuleExportSyntax>())
        {
            foreach (Token name in export.ExportedNames)
                if (!exportedNames.Add(name.Value!))
                    throw new EarlySyntaxError("Duplicate export name", name.Start, name.End);
            if (export.Request is not null) continue;
            foreach (ExportSpecifierSyntax specifier in export.Specifiers)
            {
                Token name = specifier.LocalName;
                if (!declaredNames.Contains(name.Value!))
                    throw new EarlySyntaxError("Export refers to an undeclared binding", name.Start, name.End);
            }
        }
    }

    private static Context ValidateNode(object value, Context context)
    {
        if (context.Strict && value is IStrictValidatedSyntax strictSyntax) strictSyntax.ValidateStrict();
        switch (value)
        {
            case ClassBodySyntax body:
                context = context with { Scope = new PrivateScope(body.PrivateNames, context.Scope) };
                break;
            case StaticClassElementSyntax:
                context = context with { StaticMember = true };
                break;
            case ClassStaticBlockSyntax:
                context = context with
                    { SuperCall = false, ForbidArguments = true, Labels = null, CanBreak = false, CanContinue = false };
                break;
            case FunctionExpressionSyntax or FunctionDeclarationSyntax or SpecialFunctionSyntax:
                context = context with { SuperCall = false, ForbidArguments = false };
                break;
            case FunctionBodySyntax function:
                context = context with
                {
                    Labels = null, CanBreak = false, CanContinue = false,
                    Strict = context.Strict || SyntaxDirectives.UseStrict(function.Statements) is not null,
                };
                break;
            case IIterationSyntax:
                context = context with { CanBreak = true, CanContinue = true };
                if (context.Strict && value is IForEachSyntax { Target: { } iterationTarget })
                    AssignmentTarget.RequireAssignment(iterationTarget, strict: true);
                break;
            case IBreakTargetSyntax:
                context = context with { CanBreak = true };
                break;
            case LabelledSyntax labelled:
                if (context.Strict) RequireStrictIdentifier(labelled.Label);
                if (FindLabel(context.Labels, labelled.Label.Value!) is not null)
                    throw new EarlySyntaxError("Duplicate statement label", labelled.Label.Start, labelled.Label.End);
                object target = EmbeddedStatement.Unwrap(labelled.Statement);
                while (target is LabelledSyntax nested) target = EmbeddedStatement.Unwrap(nested.Statement);
                context = context with
                    { Labels = new LabelScope(labelled.Label.Value!, target is IIterationSyntax, context.Labels) };
                break;
            case JumpStatementSyntax jump:
                if (context.Strict && jump.Label is Token label) RequireStrictIdentifier(label);
                ValidateJump(jump, context);
                break;
            case SuperInvocationSyntax super when !context.SuperCall:
                throw new EarlySyntaxError("'super()' requires a derived constructor", super.Keyword.Start, super.Keyword.End);
            case IdentifierSyntax { Token.Value: "arguments" } identifier when context.ForbidArguments:
                throw new EarlySyntaxError("'arguments' is forbidden here", identifier.Start, identifier.End);
            case IdentifierSyntax identifier when context.Strict:
                RequireStrictIdentifier(identifier.Token);
                break;
            case BindingSyntax binding when context.Strict:
                foreach (Token identifier in binding.Identifiers) SyntaxDirectives.RequireStrictBinding(identifier);
                break;
            case AssignmentSyntax assignment when context.Strict && (assignment.Operator.Flags & TokenFlags.StrictContext) == 0:
                if (assignment.Operator.Value == "=") AssignmentTarget.RequireAssignment(assignment.Left, strict: true);
                else AssignmentTarget.RequireSimple(assignment.Left, strict: true);
                break;
            case UpdateSyntax update when context.Strict && (update.Operator.Flags & TokenFlags.StrictContext) == 0:
                AssignmentTarget.RequireSimple(update.Argument, strict: true);
                break;
            case Token token when context.Strict && (token.Flags & TokenFlags.LegacySyntax) != 0:
                throw new EarlySyntaxError("Legacy literal syntax is forbidden in strict mode", token.Start, token.End);
            case IWithSyntax with when context.Strict:
                throw new EarlySyntaxError("'with' is forbidden in strict mode", with.Keyword.Start, with.Keyword.End);
            case MemberSyntax { Name: Token { Kind: TokenKind.PrivateIdentifier } name }:
                RequireDeclared(context.Scope, name);
                break;
            case PrivateInSyntax brand:
                RequireDeclared(context.Scope, brand.Name);
                break;
            case UnarySyntax { Operator.Value: "delete" } delete:
                ValidateDelete(delete, context.Strict);
                break;
            case ObjectSyntax obj when !context.IsPattern:
                ValidateObjectLiteral(obj);
                break;
        }
        return context;
    }

    private static Context ChildContext(object parent, object child, Context context)
    {
        switch (parent)
        {
            case ClassTailSyntax tail:
                // The private environment of this class is unavailable in its heritage expression.
                return child is ClassBodySyntax
                    ? context with { DerivedClass = tail.Heritage is not null, StaticMember = false, Strict = true }
                    : context with { Strict = true };
            case ClassMethodSyntax method when child is not (ClassElementNameSyntax or ResumableMethodSyntax<ClassElementNameSyntax>):
                bool constructor = !context.StaticMember && method.IsOrdinary &&
                    method.Name.Property?.Name?.Value == "constructor";
                return context with { SuperCall = constructor && context.DerivedClass, ForbidArguments = false };
            case ObjectMethodSyntax or ResumableMethodSyntax<PropertyNameSyntax> or ResumableMethodSyntax<ClassElementNameSyntax>
                when child is not (PropertyNameSyntax or ClassElementNameSyntax or ResumableMethodSyntax<PropertyNameSyntax>):
                return context with { SuperCall = false, ForbidArguments = false };
            case ClassFieldSyntax when child is not ClassElementNameSyntax:
                return context with { SuperCall = false, ForbidArguments = true };
        }
        bool isPattern = parent switch
        {
            BindingSyntax => true,
            AssignmentSyntax { Operator.Value: "=" } assignment => ReferenceEquals(child, assignment.Left),
            IForEachSyntax loop => ReferenceEquals(child, loop.Target),
            ObjectPropertySyntax property => context.IsPattern && property.InitializedName is null &&
                ReferenceEquals(child, property.Value),
            ArraySyntax or SeparatedTokens<ArrayElementSyntax, CommaSyntax> or ArrayElementSyntax or ArgumentSyntax or ObjectSyntax or
                SeparatedTokens<ObjectPropertySyntax, CommaSyntax> => context.IsPattern,
            _ => false,
        };
        return context with { IsPattern = isPattern };
    }

    private static void RequireStrictIdentifier(Token name)
    {
        if (EcmaTerminals.IsStrictReserved(name.Value))
            throw new EarlySyntaxError("Invalid identifier in strict mode", name.Start, name.End);
    }

    private static void ValidateObjectLiteral(ObjectSyntax obj)
    {
        bool hasPrototype = false;
        foreach (ObjectPropertySyntax property in obj.Properties)
        {
            if (property.InitializedName is IdentifierSyntax name)
                throw new EarlySyntaxError("A shorthand initializer requires an object pattern", name.Start, name.End);
            if (!property.IsDataProperty || property.Name?.Name is not Token { Value: "__proto__" } prototype) continue;
            if (hasPrototype)
                throw new EarlySyntaxError("Duplicate prototype setter", prototype.Start, prototype.End);
            hasPrototype = true;
        }
    }

    private static LabelScope? FindLabel(LabelScope? scope, string name)
    {
        for (; scope is not null; scope = scope.Parent)
            if (scope.Name == name) return scope;
        return null;
    }

    private static void ValidateJump(JumpStatementSyntax jump, Context context)
    {
        bool continuation = jump.Keyword.Value == "continue";
        if (jump.Label is Token label)
        {
            LabelScope? target = FindLabel(context.Labels, label.Value!);
            if (target is null || continuation && !target.IsIteration)
                throw new EarlySyntaxError("Invalid jump target", label.Start, label.End);
        }
        else if (continuation ? !context.CanContinue : !context.CanBreak)
        {
            throw new EarlySyntaxError($"'{jump.Keyword.Value}' is not within a valid target",
                jump.Keyword.Start, jump.Keyword.End);
        }
    }

    private static void RequireDeclared(PrivateScope? scope, Token name)
    {
        for (; scope is not null; scope = scope.Parent)
        {
            if (scope.Names.Contains(name.Value!)) return;
        }
        throw new EarlySyntaxError($"Private name '#{name.Value}' is not declared", name.Start, name.End);
    }

    private static void ValidateDelete(UnarySyntax delete, bool strict)
    {
        IExpressionSyntax target = delete.Argument;
        while (target is ParenthesizedSyntax parenthesized) target = parenthesized.Inner;
        if (target is MemberSyntax { Name.Kind: TokenKind.PrivateIdentifier })
            throw new EarlySyntaxError("A private member cannot be deleted", target.Start, target.End);
        if (strict && target is IdentifierSyntax)
            throw new EarlySyntaxError("An identifier cannot be deleted in strict mode", target.Start, target.End);
    }
}

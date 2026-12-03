using System.Runtime.CompilerServices;

namespace Mellow.EcmaScript.Syntax;

internal static class DeclarationValidation
{
    public static HashSet<string>? CreateLexicalNameSet(Token keyword) =>
        keyword.Value == "var" ? null : new HashSet<string>(StringComparer.Ordinal);

    public static void ValidateBindingNames(Token keyword, BindingSyntax binding, HashSet<string>? lexicalNames)
    {
        bool strict = (keyword.Flags & TokenFlags.StrictContext) != 0;
        foreach (Token name in binding.Identifiers)
        {
            if (strict) SyntaxDirectives.RequireStrictBinding(name);
            if (lexicalNames is not null && (name.Value == "let" || !lexicalNames.Add(name.Value!)))
                throw new EarlySyntaxError("Invalid lexical declaration name", name.Start, name.End);
        }
    }

    public static IEnumerable<string> Validate(IEnumerable<object> statements, bool functionsAreLexical, bool allowDuplicateFunctions,
        IEnumerable<Token>? parameters = null)
    {
        Dictionary<string, (Token Name, bool OrdinaryFunction)> lexical = new(StringComparer.Ordinal);
        HashSet<string> variable = new(StringComparer.Ordinal);
        foreach (object statement in statements)
        {
            object item = statement is ModuleExportSyntax { Declaration: { } exported } ? exported : statement;
            foreach (Token name in VarNames(item)) variable.Add(name.Value!);

            object declaration = EmbeddedStatement.Unwrap(item);
            while (declaration is LabelledSyntax labelled) declaration = EmbeddedStatement.Unwrap(labelled.Statement);
            switch (declaration)
            {
                case VariableDeclarationSyntax lexicalDeclaration when lexicalDeclaration.Keyword.Value != "var":
                    foreach (Token name in lexicalDeclaration.BoundNames)
                        AddLexical(name);
                    break;
                case ClassDeclarationSyntax @class:
                    AddLexical(@class.Name);
                    break;
                case FunctionDeclarationSyntax function:
                    if (functionsAreLexical) AddLexical(function.Name, ordinaryFunction: true);
                    else variable.Add(function.Name.Value!);
                    break;
                case SpecialFunctionSyntax { Name: Token name }:
                    if (functionsAreLexical) AddLexical(name);
                    else variable.Add(name.Value!);
                    break;
                case ModuleImportSyntax import:
                    foreach (ModuleImportBinding binding in import.Bindings) AddLexical(binding.LocalName);
                    break;
                case ModuleExportSyntax { DefaultDeclaration.Name: Token defaultName }:
                    AddLexical(defaultName);
                    break;
            }
        }
        if (parameters is not null)
            foreach (Token parameter in parameters) variable.Add(parameter.Value!);
        foreach ((string name, var declaration) in lexical)
        {
            if (variable.Contains(name))
                throw new EarlySyntaxError("Conflicting declaration", declaration.Name.Start, declaration.Name.End);
        }
        return lexical.Keys.Concat(variable);

        void AddLexical(Token name, bool ordinaryFunction = false)
        {
            string value = name.Value!;
            if (lexical.TryGetValue(value, out var earlier))
            {
                if (!allowDuplicateFunctions || !ordinaryFunction || !earlier.OrdinaryFunction)
                    throw new EarlySyntaxError("Duplicate lexical declaration", name.Start, name.End);
                return;
            }
            lexical.Add(value, (name, ordinaryFunction));
        }
    }

    public static void RequireNoVarConflicts(object body, IEnumerable<Token> lexicalNames)
    {
        HashSet<string> variables = VarNames(body).Select(name => name.Value!).ToHashSet(StringComparer.Ordinal);
        foreach (Token name in lexicalNames)
            if (variables.Contains(name.Value!))
                throw new EarlySyntaxError("Conflicting declaration", name.Start, name.End);
    }

    internal static IEnumerable<Token> VarNames(object statement)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return statement switch
        {
            VariableDeclarationSyntax { Keyword.Value: "var" } declaration =>
                declaration.Declarations.SelectMany(item => item.Binding.Identifiers),
            ScriptControlSyntax script => ControlVarNames<IScriptStatementSyntax>(script.Statement),
            FunctionControlSyntax function => ControlVarNames<IStatementSyntax>(function.Statement),
            _ => [],
        };
    }

    private static IEnumerable<Token> ControlVarNames<TStatement>(IControlSyntax statement) where TStatement : class =>
        statement switch
        {
            BlockSyntax<TStatement> block => block.Statements.ToArray().SelectMany(VarNames),
            IfSyntax<TStatement> branch => VarNames(branch.Consequent).Concat(
                branch.Alternate is null ? [] : VarNames(branch.Alternate)),
            TrySyntax<TStatement> attempt => ControlVarNames<TStatement>(attempt.Body)
                .Concat(attempt.Handler is null ? [] : ControlVarNames<TStatement>(attempt.Handler.Body))
                .Concat(attempt.Finalizer is null ? [] : ControlVarNames<TStatement>(attempt.Finalizer)),
            WhileSyntax<TStatement> loop => VarNames(loop.Body),
            WithSyntax<TStatement> with => VarNames(with.Body),
            ForSyntax<TStatement> loop => (loop.Initializer.Declaration is { Keyword.Value: "var" } declaration
                ? declaration.Declarations.SelectMany(item => item.Binding.Identifiers) : []).Concat(VarNames(loop.Body)),
            ForEachSyntax<TStatement> loop => (loop.Binding is { Keyword.Value: "var" } binding
                ? binding.Binding.Identifiers : []).Concat(VarNames(loop.Body)),
            SwitchSyntax<TStatement> branch => branch.Clauses.SelectMany(clause => clause.Statements.ToArray())
                .SelectMany(VarNames),
            LabelledSyntax labelled => VarNames(labelled.Statement),
            _ => [],
        };
}

using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    private enum CompletionKind { Normal, Return, Break, Continue }

    private readonly record struct Completion(CompletionKind Kind, IValue? Value = null, string? Label = null,
        FunctionInvocation? Tail = null)
    {
        public Completion WithPreviousValue(IValue? previous) => Value is null && Tail is null ? this with { Value = previous } : this;
    }

    // ExecuteList, ExecuteStatement and Control are on the stack for every nested statement, so they return their
    // callees' completions directly. Switch expressions and Completion copies would give each case its own stack slots.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Completion ExecuteList(object[] statements, Frame frame)
    {
        Completion result = default;
        for (int index = 0; index < statements.Length; index++)
        {
            IValue? previous = result.Value;
            result = ExecuteStatement(statements[index], frame);
            if (result.Value is null && result.Tail is null) result = result with { Value = previous };
            if (result.Kind != CompletionKind.Normal) break;
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Completion ExecuteStatement(object statement, Frame frame)
    {
        StackGuard.Check();
        switch (EmbeddedStatement.Unwrap(statement))
        {
            case EmptyStatementSyntax or DebuggerStatementSyntax or SpecialFunctionSyntax:
                return default;
            case ExpressionStatementSyntax expression:
                return new(CompletionKind.Normal, Evaluate(expression.Expression, frame));
            case ReturnStatementSyntax result:
                return Return(result.Expression, frame);
            case FunctionDeclarationSyntax declaration:
                return ExecuteFunctionDeclaration(declaration, frame);
            case ClassDeclarationSyntax declaration:
                return ExecuteClassDeclaration(declaration, frame);
            case VariableDeclarationSyntax declaration:
                return ExecuteDeclaration(declaration.Keyword, declaration.Declarations, frame);
            case ThrowStatementSyntax abrupt:
                throw ThrowStatement(abrupt, frame);
            case JumpStatementSyntax jump:
                return Jump(jump);
            case LabelledSyntax labelled:
                return ExecuteLabelled(labelled, frame);
            case IControlSyntax control:
                return Control<IScriptStatementSyntax>(control, frame, null);
            default:
                throw Unsupported(statement);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Completion Jump(JumpStatementSyntax jump) =>
        new(jump.Keyword.Value == "break" ? CompletionKind.Break : CompletionKind.Continue, Label: jump.Label?.Value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ScriptException ThrowStatement(ThrowStatementSyntax abrupt, Frame frame) => new(Evaluate(abrupt.Expression, frame));

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Completion Return(IExpressionSyntax? expression, Frame frame)
    {
        object result = expression is null ? UndefinedValue.Instance
            : frame.CanTailCall ? EvaluateTailPosition(expression, frame) : Evaluate(expression, frame);
        FunctionInvocation? tail = result as FunctionInvocation;
        return new(CompletionKind.Return, tail is null ? GetValue(result) : null, null, tail);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private object EvaluateTailPosition(IExpressionSyntax expression, Frame frame)
    {
        switch (expression)
        {
            case InvocationSyntax invocation:
                return Invoke(invocation, frame, tail: true);
            case TaggedTemplateSyntax tagged:
                return InvokeTag(tagged, frame, tail: true);
            case ParenthesizedSyntax group:
                return EvaluateTailPosition(group.Inner, frame);
            case ConditionalSyntax conditional:
                return EvaluateTailPosition(Evaluate(conditional.Condition, frame).AsBool()
                    ? conditional.Consequent : conditional.Alternate, frame);
            case BinarySyntax { Operator.Value: "," or "&&" or "||" or "??" } binary:
                IValue left = Evaluate(binary.Left, frame);
                return binary.Operator.Value switch
                {
                    "&&" when !left.AsBool() => left,
                    "||" when left.AsBool() => left,
                    "??" when !Operations.IsNullish(left) => left,
                    _ => EvaluateTailPosition(binary.Right, frame),
                };
            default:
                return Evaluate(expression, frame);
        }
    }

    private Completion ExecuteControl(IControlSyntax control, Frame frame, IReadOnlySet<string>? labels = null)
    {
        // The two statement goals share the evaluation rules for the same control syntax.
        return Control<IScriptStatementSyntax>(control, frame, labels);
    }

    // Control is on the stack for every nested statement, so each case returns its callee's completion directly.
    // A Completion? result or a WithPreviousValue here gives every case its own stack temporaries.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Completion Control<T>(IControlSyntax control, Frame frame, IReadOnlySet<string>? labels) where T : class
    {
        switch (control)
        {
            case BlockSyntax<T> block:
                return ExecuteBlock(block.Statements.ToArray(), frame);
            case IfSyntax<T> branch:
                return ExecuteIf(Evaluate(branch.Test, frame).AsBool() ? branch.Consequent : branch.Alternate, frame);
            case TrySyntax<T> attempt:
                return ExecuteTryStatement(attempt, frame);
            case WithSyntax<T> with:
                return ExecuteWith(with.Target, with.Body, frame);
            case WhileSyntax<T> loop:
                return ExecuteWhile(loop, frame, labels);
            case ForSyntax<T> loop:
                return ExecuteFor(loop, frame, labels);
            case ForEachSyntax<T> loop when loop.AwaitKeyword is null:
                return ExecuteForEach(loop, frame, labels);
            case SwitchSyntax<T> branch:
                return ExecuteSwitch(branch, frame);
            default:
                if (typeof(T) == typeof(IScriptStatementSyntax)) return Control<IStatementSyntax>(control, frame, labels);
                throw Unsupported(control);
        }
    }

    // These keep their locals out of Control's frame.
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private Completion ExecuteIf(object? selected, Frame frame)
    {
        if (selected is null) return new(CompletionKind.Normal, UndefinedValue.Instance);
        Completion completion = selected is FunctionDeclarationSyntax function ? ExecuteBlock([function], frame)
            : ExecuteStatement(selected, frame);
        return completion.WithPreviousValue(UndefinedValue.Instance);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Completion ExecuteTryStatement<T>(TrySyntax<T> attempt, Frame frame) where T : class =>
        ExecuteTry(attempt, frame).WithPreviousValue(UndefinedValue.Instance);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Completion ExecuteWith(IExpressionSyntax targetExpression, object body, Frame frame)
    {
        IValue target = Conversions.ToObject(Evaluate(targetExpression, frame));
        return ExecuteStatement(body, frame with { Lexical = new ObjectEnvironment(frame.Lexical, target, true) })
            .WithPreviousValue(UndefinedValue.Instance);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private Completion ExecuteBlock(object[] statements, Frame frame)
    {
        Frame nested = frame with { Lexical = new EnvironmentRecord(frame.Lexical) };
        InstantiateLexical(statements, nested, block: true);
        return ExecuteList(statements, nested);
    }

    private Completion ExecuteTry<T>(TrySyntax<T> attempt, Frame frame) where T : class
    {
        Completion result = default;
        ScriptException? error = null;
        try
        {
            result = ExecuteBlock(attempt.Body.Statements.ToArray(), frame with { CanTailCall = false });
        }
        catch (ScriptException thrown)
        {
            error = thrown;
        }
        // A .NET catch block runs before the frames above it unwind. The script's handler runs after it, so stack
        // exhaustion in the try block leaves the handler the stack of the try statement itself.
        if (error is not null && attempt.Handler is not null)
        {
            ScriptException thrown = error;
            error = null;
            try
            {
                Frame handler = frame with
                {
                    Lexical = new EnvironmentRecord(frame.Lexical) { IsCatchEnvironment = true },
                    CanTailCall = frame.CanTailCall && attempt.Finalizer is null,
                };
                if (attempt.Handler.Binding is BindingSyntax binding)
                {
                    foreach (Token name in binding.Identifiers) handler.Lexical.CreateLexical(name.Value!, mutable: true);
                    Bind(binding.Pattern, thrown.Value, handler, handler.Lexical);
                }
                result = ExecuteBlock(attempt.Handler.Body.Statements.ToArray(), handler);
            }
            catch (ScriptException again)
            {
                error = again;
            }
        }
        if (attempt.Finalizer is not null)
        {
            Completion final = ExecuteBlock(attempt.Finalizer.Statements.ToArray(), frame);
            if (final.Kind != CompletionKind.Normal) return final;
        }
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        return result;
    }

    private Completion ExecuteLabelled(LabelledSyntax outer, Frame frame)
    {
        (object statement, HashSet<string> labels) = UnwrapLabels(outer);
        Completion result = statement is IIterationSyntax loop ? ExecuteControl(loop, frame, labels) : ExecuteStatement(statement, frame);
        return ConsumeLabelledBreak(result, labels);
    }

    private static (object Statement, HashSet<string> Labels) UnwrapLabels(LabelledSyntax outer)
    {
        HashSet<string> labels = new(StringComparer.Ordinal) { outer.Label.Value! };
        object statement = EmbeddedStatement.Unwrap(outer.Statement);
        while (statement is LabelledSyntax label)
        {
            labels.Add(label.Label.Value!);
            statement = EmbeddedStatement.Unwrap(label.Statement);
        }
        return (statement, labels);
    }

    private static Completion ConsumeLabelledBreak(Completion completion, IReadOnlySet<string> labels) =>
        completion.Kind == CompletionKind.Break && completion.Label is not null && labels.Contains(completion.Label)
            ? new(CompletionKind.Normal, completion.Value) : completion;

    private static bool Continues(Completion completion, IReadOnlySet<string>? labels) =>
        completion.Kind == CompletionKind.Normal || completion.Kind == CompletionKind.Continue &&
        (completion.Label is null || labels?.Contains(completion.Label) == true);

    private static Completion ConsumeBreak(Completion completion) =>
        completion is { Kind: CompletionKind.Break, Label: null } ? new(CompletionKind.Normal, completion.Value) : completion;

    private Completion ExecuteWhile<T>(WhileSyntax<T> loop, Frame frame, IReadOnlySet<string>? labels) where T : class
    {
        IValue value = UndefinedValue.Instance;
        bool first = true;
        while ((first && loop.TestAfterBody) || Evaluate(loop.Test, frame).AsBool())
        {
            first = false;
            Completion completion = ExecuteStatement(loop.Body, frame).WithPreviousValue(value);
            if (!Continues(completion, labels)) return ConsumeBreak(completion);
            value = completion.Value!;
        }
        return new(CompletionKind.Normal, value);
    }

    private Completion ExecuteFor<T>(ForSyntax<T> loop, Frame frame, IReadOnlySet<string>? labels) where T : class
    {
        frame = CreateForScope(loop.Initializer.Declaration, frame, out string[] perIteration);
        if (loop.Initializer.Declaration is DeclarationHeadSyntax declaration)
        {
            ExecuteDeclaration(declaration.Keyword, declaration.Declarations, frame);
        }
        else if (loop.Initializer.Expression is not null) Evaluate(loop.Initializer.Expression, frame);
        frame = NextIteration(frame, perIteration);
        IValue value = UndefinedValue.Instance;
        while (loop.Test is null || Evaluate(loop.Test, frame).AsBool())
        {
            Completion completion = ExecuteStatement(loop.Body, frame).WithPreviousValue(value);
            if (!Continues(completion, labels)) return ConsumeBreak(completion);
            value = completion.Value!;
            frame = NextIteration(frame, perIteration);
            if (loop.Afterthought is not null) Evaluate(loop.Afterthought, frame);
        }
        return new(CompletionKind.Normal, value);
    }

    private static Frame CreateForScope(DeclarationHeadSyntax? declaration, Frame frame, out string[] perIteration)
    {
        perIteration = [];
        if (declaration is null || declaration.Keyword.Value == "var") return frame;
        EnvironmentRecord scope = new(frame.Lexical);
        string[] names = declaration.Declarations.SelectMany(item => item.Binding.Identifiers).Select(name => name.Value!).ToArray();
        bool mutable = declaration.Keyword.Value == "let";
        foreach (string name in names) scope.CreateLexical(name, mutable);
        if (mutable) perIteration = names;
        return frame with { Lexical = scope };
    }

    private static Frame NextIteration(Frame previous, string[] names)
    {
        if (names.Length == 0) return previous;
        EnvironmentRecord next = new(previous.Lexical.Outer);
        foreach (string name in names) next.CreateVar(name, previous.Lexical.Get(name));
        return previous with { Lexical = next };
    }

    private Completion ExecuteForEach<T>(ForEachSyntax<T> loop, Frame frame, IReadOnlySet<string>? labels) where T : class
    {
        ForBindingSyntax? binding = loop.Binding;
        bool lexical = binding is not null && binding.Keyword.Value != "var";
        if (loop.Initializer is not null)
            // Annex B for (var x = Initializer in o): an anonymous function initializer is named after x.
            Bind(binding!.Binding.Pattern, EvaluateNamed(loop.Initializer, frame,
                (binding.Binding.Pattern as IdentifierSyntax)?.Token.Value), frame, null);

        IValue source = Evaluate(loop.Sequence, IterationFrame(binding, frame));
        bool enumerate = loop.Operator.Value == "in";
        IValue value = UndefinedValue.Instance;
        if (enumerate)
        {
            foreach (IValue key in Iteration.Keys(source))
            {
                Completion completion = ExecuteIteration(key);
                if (!Continues(completion, labels)) return ConsumeBreak(completion);
                value = completion.Value!;
            }
        }
        else
        {
            IteratorRecord iterator = IteratorRecord.Open(source);
            while (iterator.TryStep(out IValue item))
            {
                Completion completion;
                ExceptionDispatchInfo? thrown = null;
                try { completion = ExecuteIteration(item); }
                catch (ScriptException exception)
                {
                    thrown = ExceptionDispatchInfo.Capture(exception);
                    completion = default;
                }
                // Closed after the .NET catch block, which still runs at the depth of the throw (see ExecuteTry).
                if (thrown is not null)
                {
                    iterator.CloseAfterThrow();
                    thrown.Throw();
                }
                if (!Continues(completion, labels))
                {
                    iterator.Close();
                    return ConsumeBreak(completion);
                }
                value = completion.Value!;
            }
        }
        return new(CompletionKind.Normal, value);

        Completion ExecuteIteration(IValue item)
        {
            Frame iteration = IterationFrame(binding, frame);
            Bind(binding?.Binding.Pattern ?? loop.Target!, item, iteration, lexical ? iteration.Lexical : null);
            return ExecuteStatement(loop.Body, enumerate ? iteration : iteration with { CanTailCall = false })
                .WithPreviousValue(value);
        }
    }

    private static Frame IterationFrame(ForBindingSyntax? binding, Frame frame)
    {
        if (binding is null || binding.Keyword.Value == "var") return frame;
        EnvironmentRecord scope = new(frame.Lexical);
        foreach (Token name in binding.Binding.Identifiers)
            scope.CreateLexical(name.Value!, mutable: binding.Keyword.Value == "let");
        return frame with { Lexical = scope };
    }

    private Completion ExecuteSwitch<T>(SwitchSyntax<T> branch, Frame frame) where T : class
    {
        IValue discriminant = Evaluate(branch.Value, frame);
        frame = frame with { Lexical = new EnvironmentRecord(frame.Lexical) };
        InstantiateLexical(branch.Clauses.SelectMany(clause => clause.Statements.ToArray()).Cast<object>().ToArray(), frame, block: true);
        int first = -1;
        int fallback = -1;
        for (int index = 0; index < branch.Clauses.Count; index++)
        {
            IExpressionSyntax? test = branch.Clauses[index].Test;
            if (test is null) fallback = index;
            else if (Operations.StrictlyEquals(discriminant, Evaluate(test, frame)))
            {
                first = index;
                break;
            }
        }
        if (first < 0) first = fallback;
        if (first < 0) return new(CompletionKind.Normal, UndefinedValue.Instance);
        return ConsumeBreak(ExecuteList(branch.Clauses.Skip(first).SelectMany(clause => clause.Statements.ToArray()).ToArray(), frame)
            .WithPreviousValue(UndefinedValue.Instance));
    }

    private Completion ExecuteDeclaration(Token keyword, IEnumerable<DeclaratorSyntax> declarations, Frame frame)
    {
        bool variable = keyword.Value == "var";
        foreach (DeclaratorSyntax declaration in declarations)
        {
            if (declaration.Initializer is null && variable) continue;
            if (variable && declaration.Binding.Pattern is IdentifierSyntax name)
            {
                Reference binding = Resolve(name.Token.Value!, frame);
                binding.Set(EvaluateNamed(declaration.Initializer!, frame, name.Token.Value));
                continue;
            }
            IValue value = declaration.Initializer is null ? UndefinedValue.Instance
                : EvaluateNamed(declaration.Initializer, frame, (declaration.Binding.Pattern as IdentifierSyntax)?.Token.Value);
            Bind(declaration.Binding.Pattern, value, frame, variable ? null : frame.Lexical);
        }
        return default;
    }

    private static IEnumerable<(string Name, bool Mutable)> LexicalNames(IEnumerable<object> statements)
    {
        foreach (object statement in statements)
        {
            switch (EmbeddedStatement.Unwrap(statement))
            {
                case VariableDeclarationSyntax declaration when declaration.Keyword.Value != "var":
                    foreach (Token name in declaration.BoundNames) yield return (name.Value!, declaration.Keyword.Value == "let");
                    break;
                case ClassDeclarationSyntax declaration:
                    yield return (declaration.Name.Value!, true);
                    break;
            }
        }
    }

    private void InstantiateLexical(object[] statements, Frame frame, bool block)
    {
        foreach ((string name, bool mutable) in LexicalNames(statements)) frame.Lexical.CreateLexical(name, mutable);
        if (!block) return;
        foreach (FunctionDefinition function in HoistedDeclarations(statements))
        {
            string name = function.Name.Value!;
            if (!frame.Lexical.HasOwnBinding(name)) frame.Lexical.CreateLexical(name, mutable: true);
            frame.Lexical.Initialize(name, CreateFunction(function, frame));
        }
    }

    private static IEnumerable<FunctionDeclarationSyntax> HoistedFunctions(IEnumerable<object> statements)
        => DeclarationItems(statements).OfType<FunctionDeclarationSyntax>();

    private static IEnumerable<object> DeclarationItems(IEnumerable<object> statements)
    {
        foreach (object item in statements)
        {
            object declaration = EmbeddedStatement.Unwrap(item);
            while (declaration is LabelledSyntax labelled) declaration = EmbeddedStatement.Unwrap(labelled.Statement);
            yield return declaration;
        }
    }

    private readonly record struct FunctionDefinition(Token Name, FormalParametersSyntax Parameters,
        FunctionBodySyntax Body, int Start, FunctionFlavor Flavor);

    private static IEnumerable<FunctionDefinition> HoistedDeclarations(IEnumerable<object> statements)
    {
        foreach (object item in DeclarationItems(statements))
            switch (item)
            {
                case FunctionDeclarationSyntax ordinary:
                    yield return new(ordinary.Name, ordinary.Parameters, ordinary.FunctionBody, ordinary.Start, FunctionFlavor.Ordinary);
                    break;
                case SpecialFunctionSyntax { Name: Token name } special:
                    yield return new(name, special.Parameters, special.FunctionBody, special.Start, special.Flavor);
                    break;
            }
    }

    private Frame InstantiateBody(object[] statements, Frame frame, bool evalDeclarations = false,
        IReadOnlyCollection<string>? parameterNames = null)
    {
        FunctionDefinition[] functions = HoistedDeclarations(statements).Reverse()
            .DistinctBy(function => function.Name.Value!).Reverse().ToArray();
        HashSet<string> functionNames = functions.Select(function => function.Name.Value!).ToHashSet(StringComparer.Ordinal);
        string[] variables = statements.SelectMany(DeclarationValidation.VarNames).Select(token => token.Value!)
            .Distinct(StringComparer.Ordinal).Where(name => !functionNames.Contains(name)).ToArray();

        if (frame.Variable is GlobalEnvironment globals)
        {
            if (ReferenceEquals(frame.Lexical, globals))
                foreach ((string name, _) in LexicalNames(statements)) globals.ValidateLexical(name);
            foreach (FunctionDefinition function in functions.Reverse()) globals.ValidateVar(function.Name.Value!, function: true);
            foreach (string name in variables) globals.ValidateVar(name, function: false);
        }

        frame = InstantiateLegacyBlockFunctions(statements, frame, evalDeclarations, parameterNames, functionNames.Concat(variables));
        InstantiateLexical(statements, frame, block: false);
        foreach (FunctionDefinition function in functions)
        {
            string name = function.Name.Value!;
            IFunction value = CreateFunction(function, frame);
            if (frame.Variable is GlobalEnvironment environment) environment.CreateFunction(name, value, evalDeclarations);
            else
            {
                frame.Variable.CreateVar(name, value, evalDeclarations);
                frame.Variable.Set(name, value, strict: true);
            }
        }
        foreach (string name in variables) frame.Variable.CreateVar(name, UndefinedValue.Instance, evalDeclarations);
        return frame;
    }

    private static NotSupportedException Unsupported(object syntax) =>
        new($"ECMAScript evaluation for {syntax.GetType().Name} is not implemented.");
}

using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    private readonly Dictionary<FunctionFlavor, ObjectValue> functionPrototypes = [];
    private readonly Dictionary<FunctionFlavor, ObjectValue> generatorPrototypes = [];

    private void InitializeResumableFunctions()
    {
        foreach ((FunctionFlavor flavor, string name) in new[]
        {
            (FunctionFlavor.Generator, "GeneratorFunction"),
            (FunctionFlavor.Async, "AsyncFunction"),
            (FunctionFlavor.AsyncGenerator, "AsyncGeneratorFunction"),
        })
        {
            ObjectValue prototype = new(realm.FunctionPrototype);
            functionPrototypes.Add(flavor, prototype);
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue(name), false, false, true);
            DynamicFunctionConstructor constructor = new(this, name, flavor);
            realm.NativeProperties(constructor).Prototype = GlobalObject[new StringValue("Function")];
            prototype.DefineDataProperty(new StringValue("constructor"), constructor, false, false, true);
            if (flavor == FunctionFlavor.Async) continue;

            ObjectValue generator = Realm.NewObject();
            if (flavor == FunctionFlavor.Generator) GeneratorValue.InitializePrototype(generator);
            else AsyncGeneratorValue.InitializePrototype(generator);
            generator.DefineDataProperty(new StringValue("constructor"), prototype, false, false, true);
            generatorPrototypes.Add(flavor, generator);
            prototype.DefineDataProperty(new StringValue("prototype"), generator, false, false, true);
        }
    }

    private ObjectValue FunctionPrototype(FunctionFlavor flavor) =>
        flavor == FunctionFlavor.Ordinary ? realm.FunctionPrototype : functionPrototypes[flavor];

    private ObjectValue GeneratorPrototype(FunctionFlavor flavor) => generatorPrototypes[flavor];

    private IValue StartResumable(FunctionFlavor flavor, IFunction function, object[] body, IExpressionSyntax? expression,
        Frame frame)
    {
        Slot<IValue> result = new(UndefinedValue.Instance);
        IEnumerable<Suspension> steps = ExecuteResumableBody(body, expression, frame, result);
        if (flavor == FunctionFlavor.Async) return AsyncFunction.Start(steps, result, realm);
        IValue prototype = function[new StringValue("prototype")];
        if (!PropertyAccess.IsObject(prototype)) prototype = GeneratorPrototype(flavor);
        return flavor == FunctionFlavor.Generator
            ? new GeneratorValue(steps, result, realm, prototype)
            : new AsyncGeneratorValue(steps, result, realm, prototype);
    }

    private IEnumerable<Suspension> ExecuteResumableBody(object[] statements, IExpressionSyntax? expression,
        Frame frame, Slot<IValue> result)
    {
        if (expression is not null)
        {
            foreach (Suspension step in EvaluateResumable(expression, frame, result)) yield return step;
            yield break;
        }

        Slot<Completion> completion = new(default);
        foreach (Suspension step in ExecuteResumableList(statements, frame, completion)) yield return step;
        if (completion.Value.Kind == CompletionKind.Return) result.Value = completion.Value.Value!;
    }

    private IEnumerable<Suspension> ExecuteResumableList(IEnumerable<object> statements, Frame frame, Slot<Completion> result)
    {
        foreach (object statement in statements)
        {
            IValue? previous = result.Value.Value;
            foreach (Suspension step in ExecuteResumableStatement(statement, frame, result)) yield return step;
            result.Value = result.Value.WithPreviousValue(previous);
            if (result.Value.Kind != CompletionKind.Normal) yield break;
        }
    }

    private IEnumerable<Suspension> ExecuteResumableStatement(object statement, Frame frame, Slot<Completion> result)
    {
        StackGuard.Check();
        Slot<IValue> value = new(UndefinedValue.Instance);
        switch (EmbeddedStatement.Unwrap(statement))
        {
            case ExpressionStatementSyntax expression:
                foreach (Suspension step in EvaluateResumable(expression.Expression, frame, value)) yield return step;
                result.Value = new(CompletionKind.Normal, value.Value);
                break;
            case ReturnStatementSyntax returned:
                if (returned.Expression is not null)
                    foreach (Suspension step in EvaluateResumable(returned.Expression, frame, value)) yield return step;
                result.Value = new(CompletionKind.Return, value.Value);
                break;
            case ThrowStatementSyntax thrown:
                foreach (Suspension step in EvaluateResumable(thrown.Expression, frame, value)) yield return step;
                throw new ScriptException(value.Value);
            case VariableDeclarationSyntax declaration:
                bool variable = declaration.Keyword.Value == "var";
                foreach (DeclaratorSyntax item in declaration.Declarations)
                {
                    if (item.Initializer is null && variable) continue;
                    value.Value = UndefinedValue.Instance;
                    if (item.Initializer is not null)
                        foreach (Suspension step in EvaluateResumable(item.Initializer, frame, value,
                            (item.Binding.Pattern as IdentifierSyntax)?.Token.Value)) yield return step;
                    Bind(item.Binding.Pattern, value.Value, frame, variable ? null : frame.Lexical);
                }
                result.Value = default;
                break;
            case BlockSyntax<IStatementSyntax> block:
                foreach (Suspension step in ExecuteResumableBlock(block.Statements.ToArray(), frame, result)) yield return step;
                break;
            case BlockSyntax<IScriptStatementSyntax> block:
                foreach (Suspension step in ExecuteResumableBlock(block.Statements.ToArray(), frame, result)) yield return step;
                break;
            case IfSyntax<IStatementSyntax> branch:
                foreach (Suspension step in ExecuteResumableBranch(branch, frame, result)) yield return step;
                break;
            case IfSyntax<IScriptStatementSyntax> branch:
                foreach (Suspension step in ExecuteResumableBranch(branch, frame, result)) yield return step;
                break;
            case TrySyntax<IStatementSyntax> attempt:
                foreach (Suspension step in ExecuteResumableTry(attempt, frame, result)) yield return step;
                break;
            case TrySyntax<IScriptStatementSyntax> attempt:
                foreach (Suspension step in ExecuteResumableTry(attempt, frame, result)) yield return step;
                break;
            default:
                result.Value = ExecuteStatement(statement, frame);
                break;
        }
    }

    private IEnumerable<Suspension> ExecuteResumableBranch<T>(IfSyntax<T> branch, Frame frame, Slot<Completion> result)
        where T : class
    {
        Slot<IValue> condition = new(UndefinedValue.Instance);
        foreach (Suspension step in EvaluateResumable(branch.Test, frame, condition)) yield return step;
        object? selected = condition.Value.AsBool() ? branch.Consequent : branch.Alternate;
        result.Value = default;
        if (selected is FunctionDeclarationSyntax function)
        {
            foreach (Suspension step in ExecuteResumableBlock([function], frame, result)) yield return step;
        }
        else if (selected is not null)
            foreach (Suspension step in ExecuteResumableStatement(selected, frame, result)) yield return step;
        result.Value = result.Value.WithPreviousValue(UndefinedValue.Instance);
    }

    private IEnumerable<Suspension> ExecuteResumableBlock(object[] statements, Frame frame, Slot<Completion> result)
    {
        Frame nested = frame with { Lexical = new EnvironmentRecord(frame.Lexical) };
        InstantiateLexical(statements, nested, block: true);
        result.Value = default;
        foreach (Suspension step in ExecuteResumableList(statements, nested, result)) yield return step;
    }

    private IEnumerable<Suspension> ExecuteResumableTry<T>(TrySyntax<T> attempt, Frame frame, Slot<Completion> result)
        where T : class
    {
        Slot<ExceptionDispatchInfo?> abrupt = new(null);
        foreach (Suspension step in Capture(ExecuteResumableBlock(attempt.Body.Statements.ToArray(), frame, result), abrupt))
            yield return step;

        if (attempt.Handler is { } handler && abrupt.Value?.SourceException is ScriptException exception)
        {
            Frame catchFrame = frame with { Lexical = new EnvironmentRecord(frame.Lexical) { IsCatchEnvironment = true } };
            abrupt.Value = null;
            foreach (Suspension step in Capture(ExecuteResumableCatch(handler, catchFrame, exception.Value, result), abrupt))
                yield return step;
        }
        if (attempt.Finalizer is { } finalizer)
        {
            Slot<Completion> final = new(default);
            foreach (Suspension step in ExecuteResumableBlock(finalizer.Statements.ToArray(), frame, final)) yield return step;
            if (final.Value.Kind != CompletionKind.Normal)
            {
                result.Value = final.Value.WithPreviousValue(UndefinedValue.Instance);
                yield break;
            }
        }
        abrupt.Value?.Throw();
        result.Value = result.Value.WithPreviousValue(UndefinedValue.Instance);
    }

    private IEnumerable<Suspension> ExecuteResumableCatch<T>(CatchSyntax<T> handler, Frame frame,
        IValue error, Slot<Completion> result) where T : class
    {
        if (handler.Binding is { } binding)
        {
            foreach (Token name in binding.Identifiers) frame.Lexical.CreateLexical(name.Value!, mutable: true);
            Bind(binding.Pattern, error, frame, frame.Lexical);
        }
        foreach (Suspension step in ExecuteResumableBlock(handler.Body.Statements.ToArray(), frame, result)) yield return step;
    }

    private static IEnumerable<Suspension> Capture(IEnumerable<Suspension> steps, Slot<ExceptionDispatchInfo?> abrupt)
    {
        using IEnumerator<Suspension> iterator = steps.GetEnumerator();
        while (true)
        {
            bool more;
            try { more = iterator.MoveNext(); }
            catch (Exception error)
            {
                abrupt.Value = ExceptionDispatchInfo.Capture(error);
                yield break;
            }
            if (!more) yield break;
            yield return iterator.Current;
        }
    }

    private IEnumerable<Suspension> EvaluateResumable(IExpressionSyntax expression, Frame frame, Slot<IValue> result,
        string? inferredName = null)
    {
        StackGuard.Check();
        Slot<IValue> operand = new(UndefinedValue.Instance);
        switch (expression)
        {
            case AwaitSyntax awaiting:
                foreach (Suspension step in EvaluateResumable(awaiting.Expression, frame, operand)) yield return step;
                Suspension awaitStep = new(SuspensionKind.Await, operand.Value);
                yield return awaitStep;
                result.Value = awaitStep.Result();
                break;
            case YieldSyntax yielding:
                if (yielding.Value is not null)
                    foreach (Suspension step in EvaluateResumable(yielding.Value, frame, operand)) yield return step;
                if (yielding.Delegated)
                {
                    foreach (Suspension step in Resumable.DelegateYield(operand.Value, yielding, result)) yield return step;
                    break;
                }
                Suspension yieldStep = new(SuspensionKind.Yield, operand.Value);
                yield return yieldStep;
                result.Value = yieldStep.Result();
                break;
            case ParenthesizedSyntax group:
                foreach (Suspension step in EvaluateResumable(group.Inner, frame, result, inferredName)) yield return step;
                break;
            case AssignmentSyntax assignment:
                foreach (Suspension step in AssignResumable(assignment, frame, result)) yield return step;
                break;
            case BinarySyntax binary:
                foreach (Suspension step in EvaluateResumable(binary.Left, frame, operand)) yield return step;
                string operation = binary.Operator.Value!;
                if (ShouldShortCircuit(operation, operand.Value))
                {
                    result.Value = operand.Value;
                    break;
                }
                foreach (Suspension step in EvaluateResumable(binary.Right, frame, result)) yield return step;
                result.Value = ApplyBinary(operation, operand.Value, result.Value);
                break;
            case ConditionalSyntax branch:
                foreach (Suspension step in EvaluateResumable(branch.Condition, frame, operand)) yield return step;
                foreach (Suspension step in EvaluateResumable(operand.Value.AsBool() ? branch.Consequent : branch.Alternate, frame, result))
                    yield return step;
                break;
            case InvocationSyntax invocation:
                object callee = EvaluateReference(invocation.Callee, frame);
                if (ReferenceEquals(callee, shortCircuit) ||
                    invocation.Optional && Operations.IsNullish(operand.Value = GetValue(callee)))
                {
                    result.Value = UndefinedValue.Instance;
                    break;
                }
                IValue function = invocation.Optional ? operand.Value : GetValue(callee);
                List<IValue> args = [];
                foreach (ArgumentSyntax argument in invocation.Arguments.Items?.ToArray() ?? [])
                {
                    foreach (Suspension step in EvaluateResumable(argument.Value, frame, operand)) yield return step;
                    if (argument.Spread is null) args.Add(operand.Value);
                    else args.AddRange(Iteration.Values(operand.Value, "spread"));
                }
                IValue receiver = (callee as Reference)?.ThisValue ?? UndefinedValue.Instance;
                result.Value = InvokeResolved(invocation, callee, function, receiver, args, frame);
                break;
            default:
                result.Value = EvaluateNamed(expression, frame, inferredName);
                break;
        }
    }

    private IEnumerable<Suspension> AssignResumable(AssignmentSyntax assignment, Frame frame, Slot<IValue> result)
    {
        string operation = assignment.Operator.Value!;
        if (operation == "=" && assignment.Left is ObjectSyntax or ArraySyntax)
        {
            foreach (Suspension step in EvaluateResumable(assignment.Right, frame, result)) yield return step;
            Bind(assignment.Left, result.Value, frame, null);
            yield break;
        }

        Reference target = RequireReference(assignment.Left, frame);
        IValue? previous = operation == "=" ? null : target.Get();
        if (previous is not null && ShouldShortCircuit(operation[..^1], previous))
        {
            result.Value = previous;
            yield break;
        }
        foreach (Suspension step in EvaluateResumable(assignment.Right, frame, result, operation == "=" ? target.Name : null))
            yield return step;
        if (previous is not null) result.Value = ApplyBinary(operation[..^1], previous, result.Value);
        target.Set(result.Value);
    }

    private sealed class ResumableScriptFunction : ScriptFunction
    {
        private readonly FunctionFlavor flavor;

        public ResumableScriptFunction(string name, int length, FunctionBody execute, string? sourceText,
            FunctionFlavor flavor, ObjectValue functionPrototype, ObjectValue? generatorPrototype)
            : base(name, length, execute, sourceText, functionPrototype)
        {
            this.flavor = flavor;
            if (generatorPrototype is not null)
                DefineDataProperty(new StringValue("prototype"), new ObjectValue(generatorPrototype), true, false, false);
        }

        public override IValue Call(IValue thisValue, IEnumerable<IValue> arguments)
        {
            if (flavor != FunctionFlavor.Async) return base.Call(thisValue, arguments);
            try { return base.Call(thisValue, arguments); }
            catch (Exception error) { return PromiseValue.Rejected(ScriptException.ToValue(error)); }
        }
    }
}

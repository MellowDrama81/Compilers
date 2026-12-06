using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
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
            realm.ResumableFunctionPrototypes.Add(flavor, prototype);
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue(name), false, false, true);
            DynamicFunctionConstructor constructor = new(this, name, flavor);
            realm.NativeProperties(constructor).Prototype = GlobalObject[new StringValue("Function")];
            prototype.DefineDataProperty(new StringValue("constructor"), constructor, false, false, true);
            if (flavor == FunctionFlavor.Async) continue;

            ObjectValue generator = flavor == FunctionFlavor.AsyncGenerator
                ? new ObjectValue(realm.AsyncIteratorPrototype) : new ObjectValue(realm.IteratorPrototype);
            if (flavor == FunctionFlavor.Generator) GeneratorValue.InitializePrototype(generator, realm);
            else AsyncGeneratorValue.InitializePrototype(generator, realm);
            generator.DefineDataProperty(new StringValue("constructor"), prototype, false, false, true);
            generatorPrototypes.Add(flavor, generator);
            prototype.DefineDataProperty(new StringValue("prototype"), generator, false, false, true);
        }
    }

    private ObjectValue FunctionPrototype(FunctionFlavor flavor) =>
        FunctionPrototype(realm, flavor);

    private static ObjectValue FunctionPrototype(Realm owner, FunctionFlavor flavor) =>
        flavor == FunctionFlavor.Ordinary ? owner.FunctionPrototype : owner.ResumableFunctionPrototypes[flavor];

    private ObjectValue GeneratorPrototype(FunctionFlavor flavor) => generatorPrototypes[flavor];

    private IValue StartResumable(FunctionFlavor flavor, IFunction function, object[] body, IExpressionSyntax? expression,
        Frame frame)
    {
        Slot<IValue> result = new(UndefinedValue.Instance);
        IEnumerable<Suspension> steps = ExecuteResumableBody(body, expression,
            frame with { AsyncGenerator = flavor == FunctionFlavor.AsyncGenerator }, result);
        if (flavor == FunctionFlavor.Async) return AsyncFunction.Start(steps, result, realm, frame.Origin);
        IValue prototype = function[new StringValue("prototype")];
        if (!PropertyAccess.IsObject(prototype)) prototype = GeneratorPrototype(flavor);
        return flavor == FunctionFlavor.Generator
            ? new GeneratorValue(steps, result, realm, prototype, frame.Origin)
            : new AsyncGeneratorValue(steps, result, realm, prototype, frame.Origin);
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

    private IEnumerable<Suspension> ExecuteResumableStatement(object statement, Frame frame, Slot<Completion> result,
        IReadOnlySet<string>? labels = null)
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
                {
                    foreach (Suspension step in EvaluateResumable(returned.Expression, frame, value)) yield return step;
                    if (frame.AsyncGenerator)
                    {
                        Suspension awaited = new(SuspensionKind.Await, value.Value);
                        yield return awaited;
                        value.Value = awaited.Result();
                    }
                }
                result.Value = new(CompletionKind.Return, value.Value);
                break;
            case ThrowStatementSyntax thrown:
                foreach (Suspension step in EvaluateResumable(thrown.Expression, frame, value)) yield return step;
                throw new ScriptException(value.Value);
            case VariableDeclarationSyntax declaration:
                foreach (Suspension step in ExecuteResumableDeclaration(declaration.Keyword, declaration.Declarations, frame)) yield return step;
                result.Value = default;
                break;
            case ClassDeclarationSyntax declaration:
                string className = declaration.Name.Value!;
                foreach (Suspension step in DefineResumableClass(declaration.Definition, className, className,
                    frame, declaration.Start, value)) yield return step;
                frame.Lexical.Initialize(className, value.Value);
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
            case ForEachSyntax<IStatementSyntax> loop:
                foreach (Suspension step in ExecuteResumableForEach(loop, frame, result, labels)) yield return step;
                break;
            case ForEachSyntax<IScriptStatementSyntax> loop:
                foreach (Suspension step in ExecuteResumableForEach(loop, frame, result, labels)) yield return step;
                break;
            case ForSyntax<IStatementSyntax> loop:
                foreach (Suspension step in ExecuteResumableFor(loop, frame, result, labels)) yield return step;
                break;
            case ForSyntax<IScriptStatementSyntax> loop:
                foreach (Suspension step in ExecuteResumableFor(loop, frame, result, labels)) yield return step;
                break;
            case WhileSyntax<IStatementSyntax> loop:
                foreach (Suspension step in ExecuteResumableWhile(loop, frame, result, labels)) yield return step;
                break;
            case WhileSyntax<IScriptStatementSyntax> loop:
                foreach (Suspension step in ExecuteResumableWhile(loop, frame, result, labels)) yield return step;
                break;
            case SwitchSyntax<IStatementSyntax> branch:
                foreach (Suspension step in ExecuteResumableSwitch(branch, frame, result)) yield return step;
                break;
            case SwitchSyntax<IScriptStatementSyntax> branch:
                foreach (Suspension step in ExecuteResumableSwitch(branch, frame, result)) yield return step;
                break;
            case WithSyntax<IStatementSyntax> with:
                foreach (Suspension step in ExecuteResumableWith(with, frame, result)) yield return step;
                break;
            case WithSyntax<IScriptStatementSyntax> with:
                foreach (Suspension step in ExecuteResumableWith(with, frame, result)) yield return step;
                break;
            case LabelledSyntax label:
                (object inner, HashSet<string> targets) = UnwrapLabels(label);
                foreach (Suspension step in ExecuteResumableStatement(inner, frame, result, targets)) yield return step;
                result.Value = ConsumeLabelledBreak(result.Value, targets);
                break;
            default:
                result.Value = ExecuteStatement(statement, frame);
                break;
        }
    }

    private IEnumerable<Suspension> ExecuteResumableWith<T>(WithSyntax<T> with, Frame frame, Slot<Completion> result)
        where T : class
    {
        Slot<IValue> value = new(UndefinedValue.Instance);
        foreach (Suspension step in EvaluateResumable(with.Target, frame, value)) yield return step;
        Frame scope = frame with { Lexical = new ObjectEnvironment(frame.Lexical, Conversions.ToObject(value.Value), true) };
        foreach (Suspension step in ExecuteResumableStatement(with.Body, scope, result)) yield return step;
        result.Value = result.Value.WithPreviousValue(UndefinedValue.Instance);
    }

    private IEnumerable<Suspension> ExecuteResumableDeclaration(Token keyword, IEnumerable<DeclaratorSyntax> declarations, Frame frame)
    {
        bool variable = keyword.Value == "var";
        Slot<IValue> value = new(UndefinedValue.Instance);
        foreach (DeclaratorSyntax item in declarations)
        {
            if (item.Initializer is null && variable) continue;
            string? name = (item.Binding.Pattern as IdentifierSyntax)?.Token.Value;
            Reference? binding = variable && name is not null ? Resolve(name, frame) : null;
            value.Value = UndefinedValue.Instance;
            if (item.Initializer is not null)
                foreach (Suspension step in EvaluateResumable(item.Initializer, frame, value, name)) yield return step;
            if (binding is not null) binding.Set(value.Value);
            else
                foreach (Suspension step in BindResumable(item.Binding.Pattern, value.Value, frame, variable ? null : frame.Lexical)) yield return step;
        }
    }

    private IEnumerable<Suspension> ExecuteResumableWhile<T>(WhileSyntax<T> loop, Frame frame, Slot<Completion> result,
        IReadOnlySet<string>? labels) where T : class
    {
        Slot<IValue> test = new(UndefinedValue.Instance);
        IValue previous = UndefinedValue.Instance;
        bool first = true;
        while (true)
        {
            if (!first || !loop.TestAfterBody)
            {
                foreach (Suspension step in EvaluateResumable(loop.Test, frame, test)) yield return step;
                if (!test.Value.AsBool()) break;
            }
            first = false;
            foreach (Suspension step in ExecuteResumableStatement(loop.Body, frame, result)) yield return step;
            result.Value = result.Value.WithPreviousValue(previous);
            if (!Continues(result.Value, labels))
            {
                result.Value = ConsumeBreak(result.Value);
                yield break;
            }
            previous = result.Value.Value!;
        }
        result.Value = new(CompletionKind.Normal, previous);
    }

    private IEnumerable<Suspension> ExecuteResumableFor<T>(ForSyntax<T> loop, Frame frame, Slot<Completion> result,
        IReadOnlySet<string>? labels) where T : class
    {
        Slot<IValue> value = new(UndefinedValue.Instance);
        frame = CreateForScope(loop.Initializer.Declaration, frame, out string[] perIteration);
        if (loop.Initializer.Declaration is { } declaration)
            foreach (Suspension step in ExecuteResumableDeclaration(declaration.Keyword, declaration.Declarations, frame)) yield return step;
        else if (loop.Initializer.Expression is { } initializer)
            foreach (Suspension step in EvaluateResumable(initializer, frame, value)) yield return step;

        frame = NextIteration(frame, perIteration);
        IValue previous = UndefinedValue.Instance;
        while (true)
        {
            if (loop.Test is { } test)
            {
                foreach (Suspension step in EvaluateResumable(test, frame, value)) yield return step;
                if (!value.Value.AsBool()) break;
            }
            foreach (Suspension step in ExecuteResumableStatement(loop.Body, frame, result)) yield return step;
            result.Value = result.Value.WithPreviousValue(previous);
            if (!Continues(result.Value, labels))
            {
                result.Value = ConsumeBreak(result.Value);
                yield break;
            }
            previous = result.Value.Value!;
            frame = NextIteration(frame, perIteration);
            if (loop.Afterthought is { } afterthought)
                foreach (Suspension step in EvaluateResumable(afterthought, frame, value)) yield return step;
        }
        result.Value = new(CompletionKind.Normal, previous);
    }

    private IEnumerable<Suspension> ExecuteResumableSwitch<T>(SwitchSyntax<T> branch, Frame frame,
        Slot<Completion> result) where T : class
    {
        Slot<IValue> value = new(UndefinedValue.Instance);
        foreach (Suspension step in EvaluateResumable(branch.Value, frame, value)) yield return step;
        IValue discriminant = value.Value;
        frame = frame with { Lexical = new EnvironmentRecord(frame.Lexical) };
        InstantiateLexical(branch.Clauses.SelectMany(clause => clause.Statements.ToArray()).Cast<object>().ToArray(), frame, block: true);
        int start = -1;
        int fallback = -1;
        for (int index = 0; index < branch.Clauses.Count; index++)
        {
            if (branch.Clauses[index].Test is not { } test)
            {
                fallback = index;
                continue;
            }
            foreach (Suspension step in EvaluateResumable(test, frame, value)) yield return step;
            if (!Operations.StrictlyEquals(discriminant, value.Value)) continue;
            start = index;
            break;
        }
        if (start < 0) start = fallback;
        result.Value = new(CompletionKind.Normal, UndefinedValue.Instance);
        if (start >= 0)
            foreach (Suspension step in ExecuteResumableList(branch.Clauses.Skip(start).SelectMany(clause => clause.Statements.ToArray()), frame, result))
                yield return step;
        result.Value = ConsumeBreak(result.Value);
    }

    private IEnumerable<Suspension> ExecuteResumableForEach<T>(ForEachSyntax<T> loop, Frame frame, Slot<Completion> result,
        IReadOnlySet<string>? labels)
        where T : class
    {
        ForBindingSyntax? binding = loop.Binding;
        if (loop.Initializer is not null)
        {
            Slot<IValue> value = new(UndefinedValue.Instance);
            foreach (Suspension step in EvaluateResumable(loop.Initializer, frame, value,
                (binding!.Binding.Pattern as IdentifierSyntax)?.Token.Value)) yield return step;
            foreach (Suspension step in BindResumable(binding!.Binding.Pattern, value.Value, frame, null)) yield return step;
        }

        Slot<IValue> source = new(UndefinedValue.Instance);
        foreach (Suspension step in EvaluateResumable(loop.Sequence, IterationFrame(binding, frame), source)) yield return step;

        IValue previous = UndefinedValue.Instance;
        bool lexical = binding is not null && binding.Keyword.Value != "var";
        if (loop.Operator.Value == "in")
        {
            foreach (IValue key in Iteration.Keys(source.Value))
            {
                foreach (Suspension step in ExecuteIteration(key)) yield return step;
                if (!Continues(result.Value, labels))
                {
                    result.Value = ConsumeBreak(result.Value);
                    yield break;
                }
                previous = result.Value.Value!;
            }
        }
        else
        {
            bool asynchronous = loop.AwaitKeyword is not null;
            IteratorRecord iterator = IteratorRecord.Open(source.Value, asynchronous);
            Slot<IValue?> item = new(null);
            while (true)
            {
                if (asynchronous)
                    foreach (Suspension step in iterator.StepAsync(item)) yield return step;
                else
                    item.Value = iterator.TryStep(out IValue value) ? value : null;
                if (item.Value is null) break;

                Slot<ExceptionDispatchInfo?> abrupt = new(null);
                foreach (Suspension step in Capture(ExecuteIteration(item.Value), abrupt)) yield return step;
                if (abrupt.Value is not null || !Continues(result.Value, labels))
                {
                    bool throwing = abrupt.Value is not null && abrupt.Value.SourceException is not GeneratorReturn;
                    if (asynchronous)
                    {
                        Slot<ExceptionDispatchInfo?> closeError = new(null);
                        foreach (Suspension step in Capture(iterator.CloseAsync(), closeError)) yield return step;
                        if (!throwing) closeError.Value?.Throw();
                    }
                    else if (throwing) iterator.CloseAfterThrow();
                    else iterator.Close();
                    abrupt.Value?.Throw();
                    result.Value = ConsumeBreak(result.Value);
                    yield break;
                }
                previous = result.Value.Value!;
            }
        }
        result.Value = new(CompletionKind.Normal, previous);

        IEnumerable<Suspension> ExecuteIteration(IValue item)
        {
            Frame iteration = IterationFrame(binding, frame);
            foreach (Suspension step in BindResumable(binding?.Binding.Pattern ?? loop.Target!, item,
                iteration, lexical ? iteration.Lexical : null)) yield return step;
            result.Value = default;
            foreach (Suspension step in ExecuteResumableStatement(loop.Body, iteration, result)) yield return step;
            result.Value = result.Value.WithPreviousValue(previous);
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
            foreach (Suspension step in BindResumable(binding.Pattern, error, frame, frame.Lexical)) yield return step;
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
                    foreach (Suspension step in DelegateYield(operand.Value, frame.AsyncGenerator, result)) yield return step;
                    break;
                }
                Suspension yieldStep = new(SuspensionKind.Yield, operand.Value);
                yield return yieldStep;
                if (frame.AsyncGenerator && yieldStep.ResumeKind == ResumeKind.Return)
                {
                    Suspension awaited = new(SuspensionKind.Await, yieldStep.ResumeValue);
                    yield return awaited;
                    throw new GeneratorReturn(awaited.Result());
                }
                result.Value = yieldStep.Result();
                break;
            case ParenthesizedSyntax group:
                foreach (Suspension step in EvaluateResumable(group.Inner, frame, result, inferredName)) yield return step;
                break;
            case ImportCallSyntax import:
                foreach (Suspension step in EvaluateResumable(import.Specifier, frame, operand)) yield return step;
                Slot<IValue> options = new(UndefinedValue.Instance);
                if (import.Options is not null)
                    foreach (Suspension step in EvaluateResumable(import.Options, frame, options)) yield return step;
                result.Value = ImportModule(operand.Value, options.Value);
                break;
            case AssignmentSyntax assignment:
                foreach (Suspension step in AssignResumable(assignment, frame, result)) yield return step;
                break;
            case PrivateInSyntax brand:
                foreach (Suspension step in EvaluateResumable(brand.Target, frame, operand)) yield return step;
                result.Value = CheckPrivateBrand(brand, operand.Value, frame);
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
            case MemberSyntax or SuperPropertySyntax or InvocationSyntax:
                Slot<object> target = new(UndefinedValue.Instance);
                foreach (Suspension step in EvaluateResumableReference(expression, frame, target)) yield return step;
                result.Value = GetValue(target.Value);
                break;
            case UnarySyntax unary:
                Slot<object> unaryTarget = new(UndefinedValue.Instance);
                foreach (Suspension step in EvaluateResumableReference(unary.Argument, frame, unaryTarget)) yield return step;
                result.Value = ApplyUnary(unary.Operator.Value!, unaryTarget.Value);
                break;
            case UpdateSyntax update:
                Slot<object> updateTarget = new(UndefinedValue.Instance);
                foreach (Suspension step in EvaluateResumableReference(update.Argument, frame, updateTarget)) yield return step;
                result.Value = ApplyUpdate(update, RequireReference(updateTarget.Value));
                break;
            case NewSyntax construct:
                foreach (Suspension step in EvaluateResumable(construct.Callee, frame, operand)) yield return step;
                IValue constructor = operand.Value;
                List<IValue> constructorArgs = [];
                foreach (Suspension step in ReadResumableArguments(construct.Arguments, frame, constructorArgs)) yield return step;
                IFunction callable = CallOperations.RequireConstructor(constructor);
                result.Value = CallOperations.Construct(callable, constructorArgs, callable);
                break;
            case SuperInvocationSyntax super:
                ClassConstruction construction = frame.Construction!;
                IValue superConstructor = construction.SuperConstructor;
                List<IValue> args = [];
                foreach (Suspension step in ReadResumableArguments(super.Arguments, frame, args)) yield return step;
                result.Value = construction.Super(superConstructor, args);
                break;
            case ArraySyntax array:
                List<IValue> elements = [];
                foreach (ArrayElementSyntax element in array.Elements)
                {
                    if (element.Argument is not { } argument)
                    {
                        elements.Add(ListValue.Hole);
                        continue;
                    }
                    foreach (Suspension step in EvaluateResumable(argument.Value, frame, operand)) yield return step;
                    AppendArgument(elements, argument, operand.Value);
                }
                result.Value = new ListValue(elements);
                break;
            case ObjectSyntax literal:
                foreach (Suspension step in ReadResumableObject(literal, frame, result)) yield return step;
                break;
            case ClassExpressionSyntax type:
                string? name = type.Name?.Value;
                foreach (Suspension step in DefineResumableClass(type.Definition, name, name ?? inferredName ?? "",
                    frame, type.Start, result)) yield return step;
                break;
            case TemplateSyntax template:
                System.Text.StringBuilder text = new(template.Parts.Head.Value);
                if (template.Parts.Substitution is { } substitution)
                {
                    foreach (Suspension step in EvaluateResumable(substitution, frame, operand)) yield return step;
                    text.Append(operand.Value.AsString());
                }
                for (TemplateRest? rest = template.Parts.Rest; rest is not null; rest = rest.Rest)
                {
                    text.Append(rest.Part.Value);
                    if (rest.Substitution is null) continue;
                    foreach (Suspension step in EvaluateResumable(rest.Substitution, frame, operand)) yield return step;
                    text.Append(operand.Value.AsString());
                }
                result.Value = new StringValue(text.ToString());
                break;
            case TaggedTemplateSyntax tagged:
                Slot<object> taggedTarget = new(UndefinedValue.Instance);
                foreach (Suspension step in EvaluateResumableReference(tagged.Tag, frame, taggedTarget)) yield return step;
                IValue tag = GetValue(taggedTarget.Value);
                TemplatePartsSyntax parts = tagged.Template;
                List<IValue> taggedArgs = [templateObjects.GetValue(parts, value => CreateTemplateObject(value, frame.Source))];
                if (parts.Substitution is not null)
                {
                    foreach (Suspension step in EvaluateResumable(parts.Substitution, frame, operand)) yield return step;
                    taggedArgs.Add(operand.Value);
                }
                for (TemplateRest? rest = parts.Rest; rest?.Substitution is not null; rest = rest.Rest)
                {
                    foreach (Suspension step in EvaluateResumable(rest.Substitution, frame, operand)) yield return step;
                    taggedArgs.Add(operand.Value);
                }
                result.Value = (IValue)InvokeCallable(tag, (taggedTarget.Value as Reference)?.ThisValue ?? UndefinedValue.Instance, taggedArgs);
                break;
            default:
                result.Value = EvaluateNamed(expression, frame, inferredName);
                break;
        }
    }

    private static IEnumerable<Suspension> DelegateYield(IValue source, bool asynchronous, Slot<IValue> result)
    {
        IteratorRecord iterator = IteratorRecord.Open(source, asynchronous);
        ResumeKind kind = ResumeKind.Next;
        IValue sent = UndefinedValue.Instance;
        while (true)
        {
            IValue? response = iterator.Invoke(kind, [sent]);
            if (response is null)
            {
                if (kind == ResumeKind.Return)
                {
                    if (asynchronous)
                    {
                        Suspension awaited = new(SuspensionKind.Await, sent);
                        yield return awaited;
                        sent = awaited.Result();
                    }
                    throw new GeneratorReturn(sent);
                }
                if (asynchronous)
                    foreach (Suspension step in iterator.CloseAsync()) yield return step;
                else iterator.Close();
                throw EnvironmentRecord.Error("TypeError", "The delegated iterator has no throw method");
            }
            if (asynchronous)
            {
                Suspension awaited = new(SuspensionKind.Await, response);
                yield return awaited;
                response = awaited.Result();
            }
            IteratorRecord.RequireObject(response);
            if (IteratorRecord.IsComplete(response))
            {
                IValue value = IteratorRecord.ValueOf(response);
                if (kind == ResumeKind.Return) throw new GeneratorReturn(value);
                result.Value = value;
                yield break;
            }
            Suspension forwarded = new(SuspensionKind.DelegatedYield,
                asynchronous ? IteratorRecord.ValueOf(response) : response);
            yield return forwarded;
            kind = forwarded.ResumeKind;
            sent = forwarded.ResumeValue;
            if (asynchronous && kind == ResumeKind.Return)
            {
                Suspension awaited = new(SuspensionKind.Await, sent);
                yield return awaited;
                if (awaited.ResumeKind == ResumeKind.Throw) kind = ResumeKind.Throw;
                sent = awaited.ResumeValue;
            }
        }
    }

    private IEnumerable<Suspension> EvaluateResumableReference(IExpressionSyntax expression, Frame frame, Slot<object> result)
    {
        StackGuard.Check();
        switch (expression)
        {
            case IdentifierSyntax identifier:
                result.Value = Resolve(identifier.Token.Value!, frame);
                break;
            case ParenthesizedSyntax group:
                foreach (Suspension step in EvaluateResumableReference(group.Inner, frame, result)) yield return step;
                if (ReferenceEquals(result.Value, shortCircuit)) result.Value = UndefinedValue.Instance;
                break;
            case MemberSyntax member:
                foreach (Suspension step in EvaluateResumableReference(member.Target, frame, result)) yield return step;
                if (ReferenceEquals(result.Value, shortCircuit)) break;
                IValue owner = GetValue(result.Value);
                if (member.Optional && Operations.IsNullish(owner))
                {
                    result.Value = shortCircuit;
                    break;
                }
                Slot<IValue> memberKey = new(UndefinedValue.Instance);
                if (member.Key is not null)
                    foreach (Suspension step in EvaluateResumable(member.Key, frame, memberKey)) yield return step;
                else memberKey.Value = MemberKey(member.Name, null, frame);
                result.Value = Reference.Property(owner, memberKey.Value, frame.Strict);
                break;
            case SuperPropertySyntax super:
                IValue receiver = frame.GetThis();
                Slot<IValue> superKey = new(UndefinedValue.Instance);
                if (super.Key is not null)
                    foreach (Suspension step in EvaluateResumable(super.Key, frame, superKey)) yield return step;
                else superKey.Value = MemberKey(super.Name, null, frame);
                result.Value = Reference.SuperProperty(PropertyAccess.PrototypeOf(frame.HomeObject!), superKey.Value, receiver, frame.Strict);
                break;
            case InvocationSyntax invocation:
                foreach (Suspension step in EvaluateResumableReference(invocation.Callee, frame, result)) yield return step;
                object callee = result.Value;
                if (ReferenceEquals(callee, shortCircuit)) break;
                IValue function = GetValue(callee);
                if (invocation.Optional && Operations.IsNullish(function))
                {
                    result.Value = shortCircuit;
                    break;
                }
                List<IValue> args = [];
                foreach (Suspension step in ReadResumableArguments(invocation.Arguments, frame, args)) yield return step;
                result.Value = InvokeResolved(invocation, callee, function, (callee as Reference)?.ThisValue ?? UndefinedValue.Instance, args, frame);
                break;
            default:
                Slot<IValue> value = new(UndefinedValue.Instance);
                foreach (Suspension step in EvaluateResumable(expression, frame, value)) yield return step;
                result.Value = value.Value;
                break;
        }
    }

    private IEnumerable<Suspension> ReadResumableArguments(CallArgumentsSyntax? arguments, Frame frame, List<IValue> values)
    {
        Slot<IValue> value = new(UndefinedValue.Instance);
        foreach (ArgumentSyntax argument in arguments?.Items?.ToArray() ?? [])
        {
            foreach (Suspension step in EvaluateResumable(argument.Value, frame, value)) yield return step;
            AppendArgument(values, argument, value.Value);
        }
    }

    private IEnumerable<Suspension> ReadResumablePropertyKey(PropertyNameSyntax name, Frame frame, Slot<IValue> result)
    {
        if (name.Expression is null) result.Value = PropertyKey(name, frame);
        else
        {
            foreach (Suspension step in EvaluateResumable(name.Expression, frame, result)) yield return step;
            result.Value = ObjectOperations.ToPropertyKey(result.Value);
        }
    }

    private IEnumerable<Suspension> ReadResumableObject(ObjectSyntax literal, Frame frame, Slot<IValue> result)
    {
        ObjectValue target = Realm.NewObject();
        Slot<IValue> key = new(UndefinedValue.Instance);
        Slot<IValue> value = new(UndefinedValue.Instance);
        foreach (ObjectPropertySyntax property in literal.Properties)
        {
            if (property.Spread is not null)
            {
                foreach (Suspension step in EvaluateResumable(property.Value!, frame, value)) yield return step;
                CopyProperties(target, value.Value);
                continue;
            }
            foreach (Suspension step in ReadResumablePropertyKey(property.Name!, frame, key)) yield return step;
            if (property.Method is { } method) DefineObjectMethod(target, key.Value, method, frame);
            else
            {
                string? name = IsPrototypeSetter(property, key.Value) ? null : NameForKey(key.Value);
                foreach (Suspension step in EvaluateResumable(property.Value!, frame, value, name)) yield return step;
                DefineObjectProperty(target, key.Value, property, value.Value);
            }
        }
        result.Value = target;
    }

    private IEnumerable<Suspension> AssignResumable(AssignmentSyntax assignment, Frame frame, Slot<IValue> result)
    {
        string operation = assignment.Operator.Value!;
        if (operation == "=" && assignment.Left is ObjectSyntax or ArraySyntax)
        {
            foreach (Suspension step in EvaluateResumable(assignment.Right, frame, result)) yield return step;
            foreach (Suspension step in BindResumable(assignment.Left, result.Value, frame, null)) yield return step;
            yield break;
        }

        Slot<object> reference = new(UndefinedValue.Instance);
        foreach (Suspension step in EvaluateResumableReference(assignment.Left, frame, reference)) yield return step;
        Reference target = RequireReference(reference.Value);
        IValue? previous = operation == "=" ? null : target.Get();
        if (previous is not null && ShouldShortCircuit(operation[..^1], previous))
        {
            result.Value = previous;
            yield break;
        }
        foreach (Suspension step in EvaluateResumable(assignment.Right, frame, result, AssignmentName(assignment)))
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

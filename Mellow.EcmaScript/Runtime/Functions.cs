using System.Runtime.CompilerServices;
using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private object Invoke(InvocationSyntax invocation, Frame frame, bool tail = false)
    {
        object callee = EvaluateReference(invocation.Callee, frame);
        if (ReferenceEquals(callee, shortCircuit)) return shortCircuit;
        IValue value = GetValue(callee);
        if (invocation.Optional && Operations.IsNullish(value)) return shortCircuit;
        IValue thisValue = (callee as Reference)?.ThisValue ?? UndefinedValue.Instance;
        IReadOnlyList<IValue> arguments = EvaluateArguments(invocation.Arguments, frame);
        if (tail && !IsDirectEval(invocation, callee, value))
            return InvokeCallable(value, thisValue, arguments, tail: true);
        return InvokeResolved(invocation, callee, value, thisValue, arguments, frame);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private IValue InvokeResolved(InvocationSyntax invocation, object callee, IValue value, IValue thisValue,
        IReadOnlyList<IValue> arguments, Frame frame)
    {
        if (IsDirectEval(invocation, callee, value))
            return EvaluateSource(Arguments.Get(arguments, 0), frame);
        return (IValue)InvokeCallable(value, thisValue, arguments);
    }

    private bool IsDirectEval(InvocationSyntax invocation, object callee, IValue value) =>
        !invocation.Optional && callee is Reference { Name: "eval" } && ReferenceEquals(value, eval);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static object InvokeCallable(IValue value, IValue receiver, IReadOnlyList<IValue> arguments, bool tail = false)
    {
        if (value is not IFunction function) throw EnvironmentRecord.Error("TypeError", "The value is not callable");
        return tail ? new FunctionInvocation(function, receiver, arguments) : function.Call(receiver, arguments);
    }

    private IReadOnlyList<IValue> EvaluateArguments(CallArgumentsSyntax? syntax, Frame frame)
    {
        if (syntax?.Items is null) return [];
        List<IValue> values = [];
        foreach (ArgumentSyntax argument in syntax.Items.ToArray()) AppendArgument(values, argument, frame);
        return values;
    }

    private void AppendArgument(List<IValue> values, ArgumentSyntax argument, Frame frame)
        => AppendArgument(values, argument, Evaluate(argument.Value, frame));

    private static void AppendArgument(List<IValue> values, ArgumentSyntax argument, IValue value)
    {
        if (argument.Spread is null) values.Add(value);
        else values.AddRange(Iteration.Values(value, "spread"));
    }

    private IFunction CreateFunction(FunctionDefinition syntax, Frame frame) =>
        CreateFunction(syntax.Parameters, syntax.Body, frame, syntax.Name.Value!,
            sourceText: frame.Source[syntax.Start..syntax.Body.End], flavor: syntax.Flavor);

    private IFunction CreateFunctionExpression(Token? identifier, FormalParametersSyntax parameters,
        FunctionBodySyntax body, string sourceText, FunctionFlavor flavor, Frame frame)
    {
        if (identifier is not Token name)
            return CreateFunction(parameters, body, frame, "", sourceText: sourceText, flavor: flavor);
        EnvironmentRecord self = new(frame.Lexical);
        self.CreateLexical(name.Value!, mutable: false, strictImmutable: false);
        IFunction function = CreateFunction(parameters, body, frame with { Lexical = self }, name.Value!,
            sourceText: sourceText, flavor: flavor);
        self.Initialize(name.Value!, function);
        return function;
    }

    private ScriptFunction CreateFunction(FormalParametersSyntax parameters, FunctionBodySyntax? body, Frame frame, string name,
        bool arrow = false, IExpressionSyntax? expression = null, IValue? homeObject = null, bool method = false,
        string? namePrefix = null, string? sourceText = null, FunctionFlavor flavor = FunctionFlavor.Ordinary)
    {
        bool strict = frame.Strict || body is not null && SyntaxDirectives.UseStrict(body.Statements) is not null;
        Frame closure = frame with { Strict = strict };
        return CreateFunction(parameters, body?.Statements.ToArray() ?? [], closure, frame.Source,
            namePrefix is null ? name : $"{namePrefix} {name}", arrow, method, expression, homeObject, sourceText, flavor);
    }

    private ScriptFunction CreateFunction(FormalParametersSyntax parameters, object[] body, Frame closure, string parameterSource,
        string name, bool arrow = false, bool method = false, IExpressionSyntax? expression = null, IValue? homeObject = null,
        string? sourceText = null, FunctionFlavor flavor = FunctionFlavor.Ordinary)
    {
        int length = parameters.Items.TakeWhile(item => item.DefaultValue is null && item.Rest is null).Count();
        // The body runs from this small frame. EnterCall's larger frame, with the parameter binding state, returns first.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        Completion ExecuteCall(IFunction self, IValue receiver, IReadOnlyList<IValue> arguments, IValue newTarget,
            ClassConstruction? construction)
        {
            StackGuard.Check();
            using IDisposable scope = realm.Enter();
            using var sourceScope = ScriptOrModule.EnterIfPresent(closure.Origin);
            Frame frame = EnterCall(self, receiver, arguments, newTarget, construction);
            if (expression is not null && flavor == FunctionFlavor.Ordinary) return Return(expression, frame);
            if (flavor != FunctionFlavor.Ordinary)
                return new(CompletionKind.Return, StartResumable(flavor, self, body, expression, frame));
            return ExecuteList(body, frame);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        Frame EnterCall(IFunction self, IValue receiver, IReadOnlyList<IValue> arguments, IValue newTarget,
            ClassConstruction? construction)
        {
            if (!arrow && !closure.Strict) receiver = Operations.IsNullish(receiver) ? GlobalObject : Conversions.ToObject(receiver);
            bool parameterExpressions = parameters.Items.Any(item => item.DefaultValue is not null || HasParameterExpressions(item.Binding.Pattern));
            EnvironmentRecord functionEnvironment = new(closure.Lexical);
            EnvironmentRecord bindings = !closure.Strict && parameterExpressions ? new EnvironmentRecord(functionEnvironment) : functionEnvironment;
            Frame frame = arrow
                ? closure with { Lexical = bindings, Variable = functionEnvironment, Source = parameterSource }
                : new(bindings, functionEnvironment, parameterSource, closure.Strict, receiver, newTarget, homeObject, true, construction,
                    Origin: closure.Origin, ImportMeta: closure.ImportMeta);
            string[] names = parameters.Items.SelectMany(item => item.Binding.Identifiers)
                .Select(token => token.Value!).Distinct(StringComparer.Ordinal).ToArray();
            foreach (string parameter in names) bindings.CreateLexical(parameter, mutable: true);

            bool argumentsNeeded = !arrow && !bindings.HasOwnBinding("arguments") &&
                (parameterExpressions || !HoistedDeclarations(body).Any(item => item.Name.Value == "arguments") &&
                    !LexicalNames(body).Any(item => item.Name == "arguments"));
            if (argumentsNeeded)
            {
                IValue argumentsObject = CreateArguments(self, arguments, parameters, bindings, closure.Strict);
                if (closure.Strict)
                {
                    bindings.CreateLexical("arguments", mutable: false);
                    bindings.Initialize("arguments", argumentsObject);
                }
                else bindings.CreateVar("arguments", argumentsObject);
            }

            for (int index = 0; index < parameters.Items.Count; index++)
            {
                ParameterSyntax parameter = parameters.Items[index];
                IValue value = parameter.Rest is null ? Arguments.Get(arguments, index) : new ListValue(arguments.Skip(index));
                if (value is UndefinedValue && parameter.DefaultValue is not null)
                    value = EvaluateNamed(parameter.DefaultValue, frame, (parameter.Binding.Pattern as IdentifierSyntax)?.Token.Value);
                Bind(parameter.Binding.Pattern, value, frame, bindings);
            }

            frame = frame with { CanTailCall = closure.Strict && flavor == FunctionFlavor.Ordinary };
            if (expression is not null && flavor == FunctionFlavor.Ordinary) return frame;
            EnvironmentRecord variable = parameterExpressions ? new EnvironmentRecord(bindings) : bindings;
            if (parameterExpressions)
            {
                HashSet<string> hoisted = HoistedDeclarations(body).Select(function => function.Name.Value!).ToHashSet(StringComparer.Ordinal);
                foreach (string name in body.SelectMany(DeclarationValidation.VarNames).Select(token => token.Value!).Distinct(StringComparer.Ordinal))
                    if (bindings.HasOwnBinding(name) && !hoisted.Contains(name)) variable.CreateVar(name, bindings.Get(name));
            }
            frame = frame with
            {
                Source = closure.Source,
                Variable = variable,
                Lexical = closure.Strict ? variable : new EnvironmentRecord(variable),
            };
            // Legacy block functions exclude only the formals; one named "arguments" still replaces the arguments object.
            return InstantiateBody(body, frame, parameterNames: names);
        }

        if (flavor != FunctionFlavor.Ordinary)
            return new ResumableScriptFunction(name, length, ExecuteCall, sourceText, flavor, FunctionPrototype(flavor),
                flavor is FunctionFlavor.Generator or FunctionFlavor.AsyncGenerator ? GeneratorPrototype(flavor) : null);
        if (arrow || method) return new ScriptFunction(name, length, ExecuteCall, sourceText);
        return new ScriptConstructor(name, length, ExecuteCall, sourceText);
    }

    private static bool HasParameterExpressions(IExpressionSyntax pattern) => pattern switch
    {
        AssignmentSyntax => true,
        ObjectSyntax obj => obj.Properties.Any(property => property.Name?.Expression is not null ||
            property.InitializedName is not null || property.Value is not null && HasParameterExpressions(property.Value)),
        ArraySyntax array => array.Elements.Any(element => element.Argument is not null && HasParameterExpressions(element.Argument.Value)),
        _ => false,
    };

    private static ObjectValue CreateArguments(IFunction function, IReadOnlyList<IValue> arguments,
        FormalParametersSyntax parameters, EnvironmentRecord bindings, bool strict)
    {
        bool mapped = !strict && parameters.IsSimple;
        MappedArguments? mappedArguments = mapped ? new MappedArguments(bindings) : null;
        ObjectValue result = mappedArguments ?? new ArgumentsObject();
        result.DefineOwn(new StringValue("length"), new IntegerValue(arguments.Count), enumerable: false);
        result.DefineOwn(SymbolValue.Iterator, Realm.Current.ArrayValuesMethod, enumerable: false);
        StringValue callee = new("callee");
        if (mapped) result.DefineOwn(callee, function, enumerable: false);
        else
        {
            NativeFunction restricted = Realm.Current.ThrowTypeError;
            result.TryDefineProperty(callee, new PropertyDescriptor(Get: restricted, Set: restricted));
        }
        for (int index = 0; index < arguments.Count; index++)
            result.DefineOwn(IndexKey(index), arguments[index]);
        if (mappedArguments is null) return result;
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int index = parameters.Items.Count - 1; index >= 0; index--)
        {
            string name = parameters.Items[index].Binding.Identifiers[0].Value!;
            if (!seen.Add(name) || index >= arguments.Count) continue;
            mappedArguments.Map(IndexKey(index), name);
        }
        return result;
    }

    private sealed class MappedArguments(EnvironmentRecord bindings) : ArgumentsObject
    {
        private readonly Dictionary<IValue, string> names = [];

        public void Map(IValue key, string name) => names.Add(key, name);

        internal override IValue ReadOwnData(IValue key, IValue value) =>
            names.TryGetValue(key, out string? name) ? bindings.Get(name) : value;

        internal override void WriteOwnData(IValue key, IValue value)
        {
            base.WriteOwnData(key, value);
            if (names.TryGetValue(key, out string? name)) bindings.Set(name, value, strict: false);
        }

        public override void DeleteOwn(IValue key)
        {
            base.DeleteOwn(key);
            names.Remove(key);
        }

        internal override bool TryDefineProperty(IValue key, PropertyDescriptor descriptor)
        {
            if (!names.TryGetValue(key, out string? name)) return base.TryDefineProperty(key, descriptor);
            PropertyDescriptor definition = descriptor is { Writable: false, Value: null }
                ? descriptor with { Value = bindings.Get(name) } : descriptor;
            if (!base.TryDefineProperty(key, definition)) return false;
            if (descriptor.Value is IValue value) bindings.Set(name, value, strict: false);
            if (descriptor.IsAccessor || descriptor.Writable == false) names.Remove(key);
            return true;
        }
    }

    private static StringValue IndexKey(int index) => new(index.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private IValue EvaluateSource(IValue code, Frame? caller)
    {
        if (code is not StringValue text) return code;
        Evaluation.Check("eval");
        using IDisposable scope = realm.Enter();
        EvalSyntaxContext syntax = new(Strict: caller?.Strict == true, InFunction: caller?.InFunction == true,
            InMethod: caller?.HomeObject is not null, InDerivedConstructor: caller?.Construction?.IsDerived == true,
            InFieldInitializer: caller?.InFieldInitializer == true, PrivateNames: caller?.Lexical.PrivateNames().ToArray());
        StatementListSyntax<IScriptStatementSyntax> parsed;
        try { parsed = ParseGoals.Eval(text.Value, syntax); }
        catch (EcmaSyntaxException error) { throw EnvironmentRecord.Error("SyntaxError", error.Message); }

        bool strict = syntax.Strict || SyntaxDirectives.UseStrict(parsed) is not null;
        Frame outer = (caller ?? GlobalFrame(text.Value, strict)) with { Origin = ScriptOrModule.Current };
        EnvironmentRecord lexical = new(outer.Lexical);
        Frame frame = outer with { Lexical = lexical, Variable = strict ? lexical : outer.Variable, Strict = strict, Source = text.Value };
        object[] statements = parsed.ToArray();
        if (!strict && caller is not null)
        {
            IEnumerable<string> declared = statements.SelectMany(DeclarationValidation.VarNames).Select(token => token.Value!)
                .Concat(HoistedDeclarations(statements).Select(function => function.Name.Value!));
            foreach (string name in declared)
                for (EnvironmentRecord? environment = caller.Lexical; !ReferenceEquals(environment, caller.Variable); environment = environment!.Outer)
                    if (!environment!.IsCatchEnvironment && environment.HasOwnBinding(name))
                        throw EnvironmentRecord.Error("SyntaxError", $"Conflicting eval declaration '{name}'");
        }
        frame = InstantiateBody(statements, frame, evalDeclarations: true);
        return ExecuteList(statements, frame).Value ?? UndefinedValue.Instance;
    }

    private IFunction CreateDynamicFunction(IReadOnlyList<IValue> arguments, FunctionFlavor flavor, IFunction? newTarget = null)
    {
        string parameters = string.Join(",", arguments.Take(Math.Max(0, arguments.Count - 1)).Select(argument => argument.AsString()));
        string body = arguments.Count == 0 ? "" : arguments[^1].AsString();
        Evaluation.Check("Function()");
        using IDisposable scope = realm.Enter();
        DynamicFunctionSyntax parsed;
        try { parsed = ParseGoals.DynamicFunction(parameters, body, flavor); }
        catch (EcmaSyntaxException error) { throw EnvironmentRecord.Error("SyntaxError", error.Message); }
        Frame frame = GlobalFrame(body, SyntaxDirectives.UseStrict(parsed.Body) is not null) with { Origin = ScriptOrModule.Current };
        string prefix = flavor switch
        {
            FunctionFlavor.Async => "async function",
            FunctionFlavor.Generator => "function*",
            FunctionFlavor.AsyncGenerator => "async function*",
            _ => "function",
        };
        ScriptFunction function = CreateFunction(parsed.Parameters, parsed.Body.ToArray(), frame, parameters, "anonymous",
            sourceText: $"{prefix} anonymous({parameters}\n) {{\n{body}\n}}", flavor: flavor);
        if (newTarget is not null)
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            function.Prototype = PropertyAccess.IsObject(prototype) ? prototype : FunctionPrototype(CallOperations.RealmOf(newTarget), flavor);
        }
        return function;
    }

    private class ScriptFunction : ObjectValue, IFunction, IRealmFunction
    {
        private readonly Realm functionRealm = Realm.Current;
        Realm IRealmFunction.Realm => functionRealm;
        private readonly FunctionBody execute;
        private readonly string? sourceText;

        public ScriptFunction(string name, int length, FunctionBody execute, string? sourceText, ObjectValue? prototype = null)
            : base(prototype ?? Realm.Current.FunctionPrototype)
        {
            this.execute = execute;
            this.sourceText = sourceText;
            DefineDataProperty(new StringValue("length"), new IntegerValue(length), false, false, true);
            SetName(name);
        }

        internal void SetName(string name) => DefineDataProperty(new StringValue("name"), new StringValue(name), false, false, true);

        public override string ToString() => sourceText ?? base.ToString();

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public virtual IValue Call(IValue thisValue, IEnumerable<IValue> arguments) =>
            Run(thisValue, arguments as IReadOnlyList<IValue> ?? arguments.ToArray(), UndefinedValue.Instance);

        internal IValue RunConstructor(IFunction function, IReadOnlyList<IValue> arguments, IValue newTarget,
            ClassConstruction construction) =>
            FinishCall(execute(function, construction.Receiver, arguments, newTarget, construction));

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        protected IValue Run(IValue receiver, IReadOnlyList<IValue> arguments, IValue newTarget) =>
            FinishCall(execute(this, receiver, arguments, newTarget, null));

        private IValue FinishCall(Completion result)
        {
            Realm callerRealm = functionRealm;
            while (result.Tail is { } tail)
            {
                using IDisposable scope = callerRealm.Enter();
                switch (tail.Function)
                {
                    case ScriptFunction script when script is not ResumableScriptFunction:
                        result = script.execute(script, tail.Receiver, tail.Arguments, UndefinedValue.Instance, null);
                        callerRealm = script.functionRealm;
                        break;
                    case BoundFunction bound:
                        result = result with { Tail = bound.PrepareCall(tail.Arguments) };
                        break;
                    case FunctionProxyValue proxy:
                        result = result with { Tail = proxy.PrepareCall(tail.Receiver, tail.Arguments) };
                        break;
                    case NativeFunction method when method.Implements(PrototypeMethods.CallMethod) || method.Implements(PrototypeMethods.ApplyMethod):
                        using (method.FunctionRealm?.Enter())
                            result = result with { Tail = method.Implements(PrototypeMethods.CallMethod) ?
                                PrototypeMethods.PrepareCall(tail.Receiver, tail.Arguments) :
                                PrototypeMethods.PrepareApply(tail.Receiver, tail.Arguments) };
                        break;
                    default:
                        return tail.Call();
                }
            }
            return result.Kind == CompletionKind.Return ? result.Value! : UndefinedValue.Instance;
        }
    }

    private delegate Completion FunctionBody(IFunction function, IValue receiver, IReadOnlyList<IValue> arguments,
        IValue newTarget, ClassConstruction? construction);

    private sealed class ScriptConstructor : ScriptFunction, IConstructor
    {
        public ScriptConstructor(string name, int length, FunctionBody execute,
            string? sourceText)
            : base(name, length, execute, sourceText)
        {
            ObjectValue prototype = Realm.NewObject();
            prototype.DefineOwn(new StringValue("constructor"), this, enumerable: false);
            DefineDataProperty(new StringValue("prototype"), prototype, true, false, false);
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            ObjectValue receiver = new(PropertyAccess.IsObject(prototype) ? prototype : CallOperations.RealmOf(newTarget).ObjectPrototype);
            IValue value = Run(receiver, arguments, newTarget);
            return PropertyAccess.IsObject(value) ? value : receiver;
        }
    }

    private sealed class DynamicFunctionConstructor : NativeFunction, IConstructor
    {
        private readonly EcmaScriptRuntime runtime;
        private readonly FunctionFlavor flavor;

        public DynamicFunctionConstructor(EcmaScriptRuntime runtime, string name = "Function", FunctionFlavor flavor = FunctionFlavor.Ordinary)
            : base(name, (_, args) => runtime.CreateDynamicFunction(args, flavor))
        {
            this.runtime = runtime;
            this.flavor = flavor;
            PrototypeObject = () => runtime.FunctionPrototype(flavor);
            FunctionRealm = runtime.realm;
            InstanceTest = value => value is IFunction;
            Arity = 1;
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget) => runtime.CreateDynamicFunction(arguments, flavor, newTarget);
    }
}

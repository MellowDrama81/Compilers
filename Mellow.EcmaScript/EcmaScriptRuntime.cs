using Mellow.Compilers;
using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

/// <summary>Evaluates ECMAScript Script and Module code in a persistent realm.</summary>
public sealed partial class EcmaScriptRuntime
{
    private readonly Realm realm = Realm.Create();
    private readonly EventLoop eventLoop = new();
    private readonly GlobalEnvironment global;
    private readonly IFunction eval;

    public EcmaScriptRuntime()
    {
        using IDisposable scope = realm.Enter();
        GlobalObject = Realm.NewObject();
        global = new GlobalEnvironment(GlobalObject);
        eval = new NativeFunction("eval", (_, args) => EvaluateSource(Arguments.Get(args, 0), null)) { Arity = 1 }.InRealm(realm);
        Dictionary<string, NativeFunction> binaryConstructors = realm.BinaryIntrinsics.Constructors
            .ToDictionary(entry => entry.Name, entry => entry.Constructor);
        realm.IntrinsicRegExpConstructor!.Initialize(realm);
        foreach (string name in Globals.Names.Concat(binaryConstructors.Keys).Distinct())
        {
            if (binaryConstructors.TryGetValue(name, out NativeFunction? binaryConstructor))
            {
                DefineGlobal(name, binaryConstructor, mutable: true);
                continue;
            }
            IValue value = name switch
            {
                "eval" => eval,
                "Function" => new DynamicFunctionConstructor(this),
                "Promise" => new PromiseConstructor(realm),
                "Iterator" => new StandardsIteratorConstructor(realm),
                "Intl" => StandardsIntl.Create(realm),
                "JSON" => StandardsJson.Create(realm),
                "RegExp" => realm.IntrinsicRegExpConstructor,
                "Proxy" => ReflectMethods.CreateProxyConstructor(realm),
                "Date" => DateMethods.CreateConstructor(realm),
                "Map" => realm.Collections.MapConstructor,
                "Set" => realm.Collections.SetConstructor,
                "WeakMap" => realm.Collections.WeakMapConstructor,
                "WeakSet" => realm.Collections.WeakSetConstructor,
                "WeakRef" => realm.Collections.WeakRefConstructor,
                "FinalizationRegistry" => realm.Collections.FinalizationRegistryConstructor,
                "BigInt" => new BigIntConstructor(realm),
                "Symbol" => new SymbolConstructor(realm),
                _ => Globals.Get(name) switch
                {
                    ErrorConstructor => realm.ErrorIntrinsic(name),
                    NamespaceValue members => members.CreateProperties(realm),
                    NativeFunction function when function.GetType() == typeof(NativeFunction) => function.InRealm(realm),
                    IValue other => other,
                },
            };
            DefineGlobal(name, value, name is not ("NaN" or "Infinity"));
        }
        DefineGlobal("globalThis", GlobalObject, mutable: true);
        DefineGlobal("Atomics", AtomicsMethods.Create(realm), mutable: true);
        DefineGlobal("escape", WebMethods.Escape.InRealm(realm), mutable: true);
        DefineGlobal("unescape", WebMethods.Unescape.InRealm(realm), mutable: true);
        ObjectOperations.Store(GlobalObject[new StringValue("Math")])!.DefineOwn(new StringValue("sumPrecise"),
            new NativeFunction("sumPrecise", (_, args) => StandardsMath.SumPrecise(Arguments.Get(args, 0))) { Arity = 1 }.InRealm(realm),
            enumerable: false);
        DefineGlobal("AggregateError", realm.ErrorIntrinsic("AggregateError"), mutable: true);
        realm.ObjectPrototype.DefineOwn(new StringValue("constructor"), GlobalObject[new StringValue("Object")], enumerable: false);
        realm.BooleanPrototype.DefineOwn(new StringValue("constructor"), GlobalObject[new StringValue("Boolean")], enumerable: false);
        realm.StringPrototype.DefineOwn(new StringValue("constructor"), GlobalObject[new StringValue("String")], enumerable: false);
        DateMethods.InitializePrototype(realm, (NativeFunction)GlobalObject[new StringValue("Date")]);
        realm.BigIntPrototype.DefineOwn(new StringValue("constructor"), GlobalObject[new StringValue("BigInt")], enumerable: false);
        realm.SymbolPrototype.DefineOwn(new StringValue("constructor"), GlobalObject[new StringValue("Symbol")], enumerable: false);
        NativeFunction number = (NativeFunction)GlobalObject[new StringValue("Number")];
        realm.NumberPrototype.DefineOwn(new StringValue("constructor"), number, enumerable: false);
        foreach (string name in new[] { "parseInt", "parseFloat" })
        {
            StringValue key = new(name);
            realm.NativeProperties(number).DefineOwn(key, GlobalObject[key], enumerable: false);
        }
        realm.IntrinsicArrayConstructor = (IFunction)GlobalObject[new StringValue("Array")];
        realm.ArrayPrototype.DefineOwn(new StringValue("constructor"), realm.IntrinsicArrayConstructor, enumerable: false);
        DefineGlobal("undefined", UndefinedValue.Instance, mutable: false);
        realm.FunctionPrototype.DefineDataProperty(new StringValue("length"), new IntegerValue(0), false, false, true);
        realm.FunctionPrototype.DefineDataProperty(new StringValue("name"), new StringValue(""), false, false, true);
        realm.FunctionPrototype.DefineOwn(new StringValue("constructor"), GlobalObject[new StringValue("Function")], enumerable: false);
        NativeFunction restricted = realm.ThrowTypeError;
        ObjectValue restrictedProperties = realm.NativeProperties(restricted);
        restrictedProperties.DefineDataProperty(new StringValue("length"), new IntegerValue(0), false, false, false);
        restrictedProperties.DefineDataProperty(new StringValue("name"), new StringValue(""), false, false, false);
        restrictedProperties.PreventExtensions();
        realm.FunctionPrototype.DefineAccessor(new StringValue("caller"), restricted, restricted, enumerable: false);
        realm.FunctionPrototype.DefineAccessor(new StringValue("arguments"), restricted, restricted, enumerable: false);
        InitializeLegacyObjectPrototype();
        InitializeResumableFunctions();
    }

    /// <summary>The object used for global property bindings and top-level <c>this</c>.</summary>
    public ObjectValue GlobalObject { get; }

    private void InitializeLegacyObjectPrototype()
    {
        NativeFunction getPrototype = new("get __proto__", (receiver, _) =>
            PropertyAccess.PrototypeOf(Conversions.ToObject(receiver)) is IValue prototype and not UndefinedValue
                ? prototype : NullValue.Instance);
        NativeFunction setPrototype = new("set __proto__", (receiver, args) =>
        {
            if (Operations.IsNullish(receiver))
                throw EnvironmentRecord.Error("TypeError", "Cannot set the prototype of null or undefined");
            IValue prototype = Arguments.Get(args, 0);
            if (PropertyAccess.IsObject(receiver) && (prototype is NullValue || PropertyAccess.IsObject(prototype)) &&
                !ObjectOperations.SetPrototype(receiver, prototype, throwing: true))
                throw EnvironmentRecord.Error("TypeError", "Cannot set the object's prototype");
            return UndefinedValue.Instance;
        }) { Arity = 1 };
        realm.ObjectPrototype.DefineAccessor(new StringValue("__proto__"), getPrototype, setPrototype, enumerable: false);

        Define("__defineGetter__", 2, (receiver, args) => DefineAccessor(receiver, args, getter: true));
        Define("__defineSetter__", 2, (receiver, args) => DefineAccessor(receiver, args, getter: false));
        Define("__lookupGetter__", 1, (receiver, args) => FindAccessor(receiver, args, getter: true));
        Define("__lookupSetter__", 1, (receiver, args) => FindAccessor(receiver, args, getter: false));

        void Define(string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> call)
        {
            NativeFunction method = new(name, call) { Arity = arity };
            realm.ObjectPrototype.DefineOwn(new StringValue(name), method.InRealm(realm), enumerable: false);
        }

        static IValue DefineAccessor(IValue receiver, IReadOnlyList<IValue> args, bool getter)
        {
            IValue target = Conversions.ToObject(receiver);
            IFunction accessor = Arguments.Function(args, 1, "define accessor");
            IValue key = ObjectOperations.ToPropertyKey(Arguments.Get(args, 0));
            PropertyDescriptor descriptor = getter ? new(true, true, Get: accessor) : new(true, true, Set: accessor);
            if (!ObjectOperations.Define(target, key, descriptor))
                throw EnvironmentRecord.Error("TypeError", "Cannot define the accessor");
            return UndefinedValue.Instance;
        }

        static IValue FindAccessor(IValue receiver, IReadOnlyList<IValue> args, bool getter)
        {
            IValue target = Conversions.ToObject(receiver);
            IValue key = ObjectOperations.ToPropertyKey(Arguments.Get(args, 0));
            while (PropertyAccess.IsObject(target))
            {
                if (ObjectOperations.GetOwnDescriptor(target, key) is PropertyDescriptor descriptor)
                    return (getter ? descriptor.Get : descriptor.Set) ?? UndefinedValue.Instance;
                target = PropertyAccess.PrototypeOf(target);
            }
            return UndefinedValue.Instance;
        }
    }

    /// <summary>Parses and evaluates a Script in this runtime's realm.</summary>
    public IValue Execute(string source, string? sourceName = null) =>
        Execute(Parser.Parse<ScriptRoot>(source, new ParseOptions(sourceName)));

    /// <summary>Evaluates a parsed Script, returning its completion value.</summary>
    public IValue Execute(ScriptRoot script) => ExecuteScript(script);

    /// <summary>Runs the jobs ready to execute in this runtime's realm.</summary>
    public void RunPendingJobs()
    {
        using IDisposable scope = realm.Enter();
        using IDisposable loop = eventLoop.Enter();
        eventLoop.RunUntilIdle();
    }

    private IValue ExecuteScript(ScriptRoot script, ModuleGraph? modules = null, string? referrer = null)
    {
        using IDisposable scope = realm.Enter();
        using IDisposable loop = eventLoop.Enter();
        IValue result = RunScript(script, modules, referrer);
        EventLoop.Current.RunUntilIdle();
        return result;
    }

    internal IValue RunScript(ScriptRoot script, ModuleGraph? modules = null, string? referrer = null)
    {
        ArgumentNullException.ThrowIfNull(script);
        using IDisposable scope = realm.Enter();
        ScriptOrModule origin = new(modules, referrer);
        using var sourceScope = ScriptOrModule.Enter(origin);
        Frame frame = GlobalFrame(script.Tree.Text, SyntaxDirectives.UseStrict(script.Statements) is not null)
            with { Origin = origin };
        object[] statements = script.Statements.ToArray();
        frame = InstantiateBody(statements, frame);
        return ExecuteList(statements, frame).Value ?? UndefinedValue.Instance;
    }

    internal IValue EvaluateHostScript(IValue source)
    {
        using IDisposable scope = realm.Enter();
        try
        {
            return RunScript(Parser.Parse<ScriptRoot>(source.AsString()));
        }
        catch (Exception exception) when (exception is ParseException or EcmaSyntaxException)
        {
            throw EnvironmentRecord.Error("SyntaxError", exception.Message);
        }
    }

    private void DefineGlobal(string name, IValue value, bool mutable) =>
        GlobalObject.DefineDataProperty(new StringValue(name), value, mutable, enumerable: false, configurable: mutable);

    private Frame GlobalFrame(string source, bool strict) =>
        new(global, global, source, strict, GlobalObject, UndefinedValue.Instance, null, false);

    private sealed record Frame(EnvironmentRecord Lexical, EnvironmentRecord Variable, string Source, bool Strict,
        IValue ThisValue, IValue NewTarget, IValue? HomeObject, bool InFunction,
        ClassConstruction? Construction = null, bool InFieldInitializer = false,
        IReadOnlySet<FunctionDeclarationSyntax>? LegacyBlockFunctions = null, bool CanTailCall = false,
        ScriptOrModule? Origin = null, ObjectValue? ImportMeta = null, bool AsyncGenerator = false)
    {
        public IValue GetThis() => (Construction?.Receiver ?? ThisValue) is IValue value and not UninitialisedThis
            ? value : throw UninitialisedThis.Error();
    }
}

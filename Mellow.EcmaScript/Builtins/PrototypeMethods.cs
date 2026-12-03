using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>The methods of <c>Object.prototype</c>, <c>Function.prototype</c> and <c>Boolean.prototype</c> (see <see cref="Realm"/>).</summary>
    internal static class PrototypeMethods
    {
        /// <summary>What every object has: <c>hasOwnProperty</c>, <c>isPrototypeOf</c>, <c>propertyIsEnumerable</c>, <c>toString</c>, <c>toLocaleString</c> and <c>valueOf</c>.</summary>
        public static IReadOnlyList<NativeFunction> Object { get; } = new[]
        {
            new NativeFunction("hasOwnProperty", (thisValue, args) => BooleanValue.From(HasOwn(thisValue, Arguments.Get(args, 0)))),
            new NativeFunction("isPrototypeOf", (thisValue, args) =>
            {
                for (IValue current = PropertyAccess.PrototypeOf(Arguments.Get(args, 0)); current is ObjectValue owner; current = owner.Prototype)
                    if (ReferenceEquals(owner, thisValue)) return BooleanValue.True;
                return BooleanValue.False;
            }),
            new NativeFunction("propertyIsEnumerable", (thisValue, args) =>
            {
                IValue key = Arguments.Get(args, 0);
                return BooleanValue.From(thisValue switch
                {
                    ObjectValue obj => obj.AllOwnKeys.Any(own => own.Enumerable && own.Key.Equals(key)),
                    _ => HasOwn(thisValue, key) && !(key is StringValue { Value: "length" }),
                });
            }),
            new NativeFunction("toString", (thisValue, args) => new StringValue($"[object {Tag(thisValue)}]")),
            new NativeFunction("toLocaleString", (thisValue, args) =>
                thisValue[new StringValue("toString")] is IFunction toString ? toString.Call(thisValue, Array.Empty<IValue>()) : new StringValue($"[object {Tag(thisValue)}]")),
            new NativeFunction("valueOf", (thisValue, args) => thisValue),
        };

        /// <summary><c>call</c>, <c>apply</c>, <c>bind</c> and <c>toString</c>, which every function has.</summary>
        public static IReadOnlyList<NativeFunction> Function { get; } = new[]
        {
            new NativeFunction("call", (thisValue, args) => Callable(thisValue, "call").Call(Arguments.Get(args, 0), args.Skip(1).ToArray())),
            new NativeFunction("apply", (thisValue, args) => Callable(thisValue, "apply").Call(Arguments.Get(args, 0), ArgumentList(Arguments.Get(args, 1)))),
            new NativeFunction("bind", (thisValue, args) => new BoundFunction(Callable(thisValue, "bind"), Arguments.Get(args, 0), args.Skip(1).ToArray())),
            new NativeFunction("toString", (thisValue, args) => new StringValue(Callable(thisValue, "toString").ToString() ?? "")),
        };

        public static IReadOnlyList<NativeFunction> Boolean { get; } = new[]
        {
            new NativeFunction("toString", (thisValue, args) => new StringValue(thisValue.AsBool() ? "true" : "false")),
            new NativeFunction("valueOf", (thisValue, args) => thisValue),
        };

        private static IFunction Callable(IValue value, string method) =>
            value as IFunction ?? throw new ScriptException(new ErrorValue("TypeError", $"Function.prototype.{method} called on something that isn't a function"));

        /// <summary>The arguments <c>apply</c> passes: a list's items, an array-like's, or none for <c>null</c> and <c>undefined</c>.</summary>
        private static IValue[] ArgumentList(IValue list) => list switch
        {
            NullValue or UndefinedValue => Array.Empty<IValue>(),
            _ when Iteration.IsIterable(list) => Iteration.Values(list, "apply's arguments").ToArray(),
            _ when PropertyAccess.IsObject(list) => Enumerable.Range(0, (int)Math.Max(0, Math.Min(list[new StringValue("length")].AsLong(), int.MaxValue)))
                .Select(index => list[new IntegerValue(index)]).ToArray(),
            _ => throw new ScriptException(new ErrorValue("TypeError", "apply's arguments must be a list or array-like object")),
        };

        /// <summary><c>value.hasOwnProperty(key)</c>.</summary>
        internal static bool HasOwn(IValue value, IValue key) => value switch
        {
            ObjectValue obj => obj.HasOwn(key),
            FunctionValue function => function.OwnPropertyStore.HasOwn(key),
            ErrorValue error => error.HasOwn(key),
            ListValue list => key is StringValue { Value: "length" } || Index(key) is long index && index >= 0 && index < list.Items.Count,
            StringValue text => key is StringValue { Value: "length" } || Index(key) is long index && index >= 0 && index < text.Value.Length,
            ProxyValue proxy => proxy.OwnKeys().Any(own => own.Equals(key) || own.AsString() == key.AsString()),
            ModuleNamespaceValue module => module.OwnProperties.Any(property => property.Key.Equals(key)),
            _ => false,
        };

        private static long? Index(IValue key) => key switch
        {
            IntegerValue integer => integer.Value,
            StringValue text when long.TryParse(text.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long parsed) => parsed,
            _ => null,
        };

        /// <summary>The tag <c>Object.prototype.toString</c> gives: <c>Array</c> in <c>[object Array]</c>.</summary>
        internal static string Tag(IValue value) =>
            value is ObjectValue or FunctionValue or ProxyValue && value[SymbolValue.ToStringTag] is StringValue tag ? tag.Value : BuiltInTag(value);

        private static string BuiltInTag(IValue value) => value switch
        {
            NullValue => "Null",
            UndefinedValue => "Undefined",
            ListValue => "Array",
            IFunction => "Function",
            ErrorValue => "Error",
            DateValue => "Date",
            RegexValue => "RegExp",
            StringValue or CharacterValue => "String",
            IntegerValue or NumberValue => "Number",
            BooleanValue => "Boolean",
            SymbolValue => "Symbol",
            BigIntValue => "BigInt",
            MapValue => "Map",
            SetValue => "Set",
            PromiseValue => "Promise",
            GeneratorValue => "Generator",
            AsyncGeneratorValue => "AsyncGenerator",
            IteratorValue => "Iterator",
            WeakRefValue => "WeakRef",
            FinalizationRegistryValue => "FinalizationRegistry",
            ArrayBufferValue => "ArrayBuffer",
            DataViewValue => "DataView",
            TypedArrayValue typed => BinaryData.Name(typed.Kind),
            _ => "Object",
        };
    }

    /// <summary>
    /// What <c>f.bind(thisValue, ...args)</c> gives: a function that calls <c>f</c> with that <c>this</c> and those
    /// arguments first. Used with <c>new</c>, it constructs with <c>f</c> instead, ignoring the bound <c>this</c>.
    /// </summary>
    public sealed class BoundFunction : IConstructor
    {
        public BoundFunction(IFunction target, IValue boundThis, IReadOnlyList<IValue> boundArguments)
        {
            Target = target;
            BoundThis = boundThis;
            BoundArguments = boundArguments;
        }

        public IFunction Target { get; }
        public IValue BoundThis { get; }
        public IReadOnlyList<IValue> BoundArguments { get; }

        public string Name => "bound " + (Target[new StringValue("name")] is StringValue name ? name.Value : "");

        public IValue Call(IValue thisValue, IEnumerable<IValue> arguments) => Target.Call(BoundThis, BoundArguments.Concat(arguments).ToArray());

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            IValue[] all = BoundArguments.Concat(arguments).ToArray();
            return Target switch
            {
                IConstructor constructor => constructor.Construct(all, ReferenceEquals(newTarget, this) ? constructor : newTarget),
                _ => throw new ScriptException(new ErrorValue("TypeError", $"{Name} is not a constructor")),
            };
        }

        public IValue this[IValue key]
        {
            get => key switch
            {
                StringValue { Value: "name" } => new StringValue(Name),
                StringValue { Value: "length" } => new IntegerValue(Math.Max(0, (Target[new StringValue("length")] is IntegerValue length ? length.Value : 0) - BoundArguments.Count)),
                _ => Realm.Current.FunctionPrototype.Get(key, this),
            };
            set => throw new ScriptException(new ErrorValue("TypeError", "A bound function's properties can't be set"));
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"function {Name}() {{ [native code] }}";
    }
}

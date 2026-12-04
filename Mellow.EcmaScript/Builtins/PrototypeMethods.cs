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
            new NativeFunction("hasOwnProperty", (thisValue, args) =>
            {
                IValue key = Arguments.Get(args, 0);
                if (Realm.Current.IsStandards)
                {
                    key = ObjectOperations.ToPropertyKey(key);
                    thisValue = Conversions.ToObject(thisValue);
                }
                return BooleanValue.From(HasOwn(thisValue, key));
            }) { Arity = 1 },
            new NativeFunction("isPrototypeOf", (thisValue, args) =>
            {
                IValue target = Arguments.Get(args, 0);
                if (!PropertyAccess.IsObject(target)) return BooleanValue.False;
                if (Realm.Current.IsStandards) thisValue = Conversions.ToObject(thisValue);
                for (IValue current = PropertyAccess.PrototypeOf(target); PropertyAccess.IsObject(current); current = PropertyAccess.PrototypeOf(current))
                    if (ReferenceEquals(current, thisValue)) return BooleanValue.True;
                return BooleanValue.False;
            }) { Arity = 1 },
            new NativeFunction("propertyIsEnumerable", (thisValue, args) =>
            {
                IValue key = Arguments.Get(args, 0);
                if (Realm.Current.IsStandards)
                {
                    key = ObjectOperations.ToPropertyKey(key);
                    return BooleanValue.From(ObjectOperations.GetOwnDescriptor(Conversions.ToObject(thisValue), key)?.Enumerable == true);
                }
                return BooleanValue.From(thisValue switch
                {
                    ObjectValue obj => obj.AllOwnKeys.Any(own => own.Enumerable && own.Key.Equals(key)),
                    ListValue { IsExotic: true } list => list.GetOwnDescriptor(key)?.Enumerable == true,
                    _ => HasOwn(thisValue, key) && !(key is StringValue { Value: "length" }),
                });
            }) { Arity = 1 },
            new NativeFunction("toString", (thisValue, args) => new StringValue($"[object {Tag(thisValue)}]")),
            new NativeFunction("toLocaleString", (thisValue, args) =>
            {
                if (Realm.Current.IsStandards)
                {
                    IValue receiver = Conversions.ToObject(thisValue);
                    IValue method = PropertyAccess.Get(receiver, new StringValue("toString"), thisValue);
                    return Callable(method, "toLocaleString").Call(thisValue, []);
                }
                return thisValue[new StringValue("toString")] is IFunction toString
                    ? toString.Call(thisValue, []) : new StringValue($"[object {Tag(thisValue)}]");
            }),
            new NativeFunction("valueOf", (thisValue, args) => Realm.Current.IsStandards ? Conversions.ToObject(thisValue) : thisValue),
        };

        internal static NativeFunction CallMethod { get; } = new("call", (receiver, args) => PrepareCall(receiver, args).Call()) { Arity = 1 };
        internal static NativeFunction ApplyMethod { get; } = new("apply", (receiver, args) => PrepareApply(receiver, args).Call()) { Arity = 2 };
        internal static NativeFunction HasInstanceMethod { get; } = new("[Symbol.hasInstance]", (receiver, args) =>
            BooleanValue.From(Operations.OrdinaryHasInstance(receiver, Arguments.Get(args, 0)))) { Arity = 1 };

        internal static FunctionInvocation PrepareCall(IValue receiver, IReadOnlyList<IValue> arguments) =>
            new(Callable(receiver, "call"), Arguments.Get(arguments, 0), arguments.Skip(1).ToArray());

        internal static FunctionInvocation PrepareApply(IValue receiver, IReadOnlyList<IValue> arguments) =>
            new(Callable(receiver, "apply"), Arguments.Get(arguments, 0), ArgumentList(Arguments.Get(arguments, 1)));

        /// <summary><c>call</c>, <c>apply</c>, <c>bind</c> and <c>toString</c>, which every function has.</summary>
        public static IReadOnlyList<NativeFunction> Function { get; } = new[]
        {
            CallMethod,
            ApplyMethod,
            new NativeFunction("bind", (thisValue, args) => new BoundFunction(Callable(thisValue, "bind"), Arguments.Get(args, 0), args.Skip(1).ToArray())) { Arity = 1 },
            new NativeFunction("toString", (receiver, _) =>
            {
                IFunction function = Callable(receiver, "toString");
                return new StringValue(Realm.Current.IsStandards && function is FunctionProxyValue or BoundFunction
                    ? "function () { [native code] }" : function.ToString() ?? "");
            }),
        };

        public static IReadOnlyList<NativeFunction> Boolean { get; } = new[]
        {
            new NativeFunction("toString", (thisValue, args) => new StringValue(BooleanValueOf(thisValue).AsBool() ? "true" : "false")),
            new NativeFunction("valueOf", (thisValue, args) => BooleanValueOf(thisValue)),
        };

        private static IValue BooleanValueOf(IValue receiver)
        {
            IValue value = PrimitiveObject.Unwrap(receiver);
            if (!Realm.Current.IsStandards || value is BooleanValue) return value;
            throw new ScriptException(new ErrorValue("TypeError", "Expected a Boolean receiver"));
        }

        private static IFunction Callable(IValue value, string method) =>
            value as IFunction ?? throw new ScriptException(new ErrorValue("TypeError", $"Function.prototype.{method} called on something that isn't a function"));

        /// <summary>The arguments <c>apply</c> passes: a list's items, an array-like's, or none for <c>null</c> and <c>undefined</c>.</summary>
        private static IValue[] ArgumentList(IValue list) => list switch
        {
            NullValue or UndefinedValue => Array.Empty<IValue>(),
            _ when Realm.Current.IsStandards => Arguments.FromArrayLike(list),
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
            _ when Realm.Current.IsStandards && value is not ErrorValue => ObjectOperations.GetOwnDescriptor(value, key) is not null,
            ErrorValue error => error.HasOwn(key),
            ListValue list => list.GetOwnDescriptor(key) is not null,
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
        internal static string Tag(IValue value)
        {
            if (!Realm.Current.IsStandards)
                return value is ObjectValue or FunctionValue or ProxyValue &&
                    PropertyAccess.Get(value, SymbolValue.ToStringTag, value) is StringValue legacyTag ? legacyTag.Value : BuiltInTag(value);
            if (value is NullValue or UndefinedValue) return BuiltInTag(value);
            IValue receiver = Conversions.ToObject(value);
            string builtIn = Globals.IsArray(receiver) ? "Array" : PrimitiveObject.Unwrap(receiver) switch
            {
                ArgumentsObject => "Arguments",
                IFunction => "Function",
                ErrorValue => "Error",
                BooleanValue => "Boolean",
                IntegerValue or NumberValue => "Number",
                StringValue or CharacterValue => "String",
                DateValue => "Date",
                RegexValue => "RegExp",
                _ => "Object",
            };
            return PropertyAccess.Get(receiver, SymbolValue.ToStringTag, receiver) is StringValue tag ? tag.Value : builtIn;
        }

        private static string BuiltInTag(IValue value) => value switch
        {
            NullValue => "Null",
            ArgumentsObject => "Arguments",
            PrimitiveObject wrapper => BuiltInTag(wrapper.Value),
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
            if (Realm.Current.IsStandards)
            {
                ObjectValue properties = new(PropertyAccess.PrototypeOf(target));
                StringValue lengthKey = new("length");
                double length = 0;
                if (ObjectOperations.GetOwnDescriptor(target, lengthKey) is not null &&
                    target[lengthKey] is IValue value and (IntegerValue or NumberValue))
                {
                    double count = value.AsDouble();
                    if (!double.IsNaN(count)) length = Math.Max(0, Math.Truncate(count) - boundArguments.Count);
                }
                properties.DefineDataProperty(lengthKey, Operations.FromDouble(length), false, false, true);
                properties.DefineDataProperty(new StringValue("name"), new StringValue(Name), false, false, true);
                OwnPropertyStore = properties;
            }
        }

        public IFunction Target { get; }
        public IValue BoundThis { get; }
        public IReadOnlyList<IValue> BoundArguments { get; }
        internal ObjectValue? OwnPropertyStore { get; }

        public string Name => "bound " + (Target[new StringValue("name")] is StringValue name ? name.Value : "");

        internal FunctionInvocation PrepareCall(IEnumerable<IValue> arguments) =>
            new(Target, BoundThis, BoundArguments.Concat(arguments).ToArray());

        public IValue Call(IValue thisValue, IEnumerable<IValue> arguments) => PrepareCall(arguments).Call();

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            IValue[] all = BoundArguments.Concat(arguments).ToArray();
            if (Realm.Current.IsStandards)
                return CallOperations.Construct(CallOperations.RequireConstructor(Target), all,
                    ReferenceEquals(newTarget, this) ? Target : newTarget);
            return Target switch
            {
                IConstructor constructor => constructor.Construct(all, ReferenceEquals(newTarget, this) ? constructor : newTarget),
                _ => throw new ScriptException(new ErrorValue("TypeError", $"{Name} is not a constructor")),
            };
        }

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is ObjectValue store ? store.Get(key, this) : key switch
            {
                StringValue { Value: "name" } => new StringValue(Name),
                StringValue { Value: "length" } => new IntegerValue(Math.Max(0, (Target[new StringValue("length")] is IntegerValue length ? length.Value : 0) - BoundArguments.Count)),
                _ => Realm.Current.FunctionPrototype.Get(key, this),
            };
            set
            {
                if (OwnPropertyStore?.TrySet(key, value, this) != true)
                    throw new ScriptException(new ErrorValue("TypeError", "A bound function's properties can't be set"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"function {Name}() {{ [native code] }}";
    }
}

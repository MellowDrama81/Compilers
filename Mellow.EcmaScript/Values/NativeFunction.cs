using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
{
    /// <summary>A function implemented in C#, such as a built-in array or string method.</summary>
    public class NativeFunction : IFunction
    {
        private readonly Func<IValue, IReadOnlyList<IValue>, IValue> implementation;
        private readonly IReadOnlyDictionary<string, IValue>? members;

        /// <param name="members">Read-only properties, for a function that's also a namespace (<c>Date</c> and <c>Date.now</c>).</param>
        public NativeFunction(string name, Func<IValue, IReadOnlyList<IValue>, IValue> implementation, IEnumerable<KeyValuePair<string, IValue>>? members = null)
        {
            Name = name;
            this.implementation = implementation;
            this.members = members?.ToDictionary(member => member.Key, member => member.Value);
        }

        public string Name { get; }
        internal int Arity { get; init; }
        internal Realm? FunctionRealm { get; init; }
        internal bool IsRealmConstructor { get; init; }
        internal IValue? FunctionParent { get; init; }
        private NativeFunction? original;

        internal bool Implements(NativeFunction method) => ReferenceEquals(original ?? this, method);

        internal NativeFunction InRealm(Realm realm)
        {
            return new NativeFunction(Name, Invoke,
                members?.Select(entry => new KeyValuePair<string, IValue>(entry.Key,
                    entry.Value.GetType() == typeof(NativeFunction) ? ((NativeFunction)entry.Value).InRealm(realm) : entry.Value)))
            {
                Arity = Arity,
                FunctionRealm = realm,
                original = original ?? this,
                IsRealmConstructor = Builtins.Globals.IsNativeConstructor(this),
                InstanceTest = InstanceTest,
                PrototypeObject = PrototypeObject is null ? null : GetPrototype,
            };

            IValue Invoke(IValue receiver, IReadOnlyList<IValue> args)
            {
                using IDisposable scope = realm.Enter();
                return implementation(receiver, args);
            }

            IValue GetPrototype()
            {
                using IDisposable scope = realm.Enter();
                return PrototypeObject!();
            }
        }

        internal ObjectValue CreateProperties(Realm realm)
        {
            ObjectValue result = new(FunctionParent ?? (this is Builtins.ErrorConstructor && FunctionRealm is not null && Name != "Error"
                ? realm.ErrorIntrinsic("Error") : realm.FunctionPrototype));
            result.DefineDataProperty(new StringValue("length"), new IntegerValue(Arity), false, false, true);
            result.DefineDataProperty(new StringValue("name"), new StringValue(Name), false, false, true);
            if (PrototypeObject is not null)
                result.DefineDataProperty(new StringValue("prototype"), PrototypeObject(), false, false, false);
            if (Name is "Array" or "Promise" && PrototypeObject is not null)
                result.DefineAccessor(SymbolValue.Species, arraySpecies.InRealm(realm), null, enumerable: false);
            if (members is not null)
                foreach ((string name, IValue value) in members)
                {
                    bool constant = name == "prototype" || value is not IFunction &&
                        (name.Length != 0 && char.IsAsciiLetterUpper(name[0]) || value is SymbolValue);
                    result.DefineDataProperty(new StringValue(name), value, !constant, false, !constant);
                }
            return result;
        }

        private static readonly NativeFunction arraySpecies = new("get [Symbol.species]", (receiver, _) => receiver);

        /// <summary>
        /// What <c>value instanceof</c> this function tests, for a built-in constructor such as <c>Map</c>. Without one,
        /// <c>instanceof</c> is always false.
        /// </summary>
        public Func<IValue, bool>? InstanceTest { get; init; }

        /// <summary>
        /// The constructor's <c>prototype</c>, for a built-in constructor such as <c>Array</c>, worked out when it's asked
        /// for, since each program has its own (see <see cref="Realm"/>).
        /// </summary>
        public Func<IValue>? PrototypeObject { get; init; }

        public IValue this[IValue key]
        {
            get
            {
                if (Realm.Current.IsStandards) return Realm.Current.NativeProperties(this).Get(key, this);
                if (members is not null && key is StringValue name && members.TryGetValue(name.Value, out IValue? member)) return member;
                return key switch
                {
                    StringValue { Value: "prototype" } when PrototypeObject is not null => PrototypeObject(),
                    StringValue { Value: "name" } => new StringValue(Name),
                    // Every function has Function.prototype's call, apply and bind.
                    _ => Realm.Current.FunctionPrototype.Get(key, this),
                };
            }
            set
            {
                if (Realm.Current.IsStandards)
                {
                    if (!Realm.Current.NativeProperties(this).TrySet(key, value, this))
                        throw new ScriptException(new ErrorValue("TypeError", $"Cannot assign property '{key}'"));
                    return;
                }
                throw new Exception("Functions have no settable properties");
            }
        }

        public IValue Call(IValue thisValue, IEnumerable<IValue> arguments) =>
            implementation(thisValue, arguments as IReadOnlyList<IValue> ?? arguments.ToArray());

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString()
        {
            if (!Realm.Current.IsStandards) return $"function {Name}() {{ [native code] }}";
            string accessor = Name.StartsWith("get ", StringComparison.Ordinal) || Name.StartsWith("set ", StringComparison.Ordinal)
                ? Name[..4] : "";
            string name = Name[accessor.Length..];
            bool wellKnownSymbol = name.StartsWith("[Symbol.", StringComparison.Ordinal) && name.EndsWith(']') &&
                IsIdentifier(name[8..^1]);
            if (name.Length > 0 && !wellKnownSymbol && !IsIdentifier(name))
                name = $"[{Builtins.Json.Quote(name)}]";
            return $"function {accessor}{name}() {{ [native code] }}";

            static bool IsIdentifier(string text) =>
                text.Length != 0 && (char.IsAsciiLetter(text[0]) || text[0] is '_' or '$') &&
                text.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '$');
        }
    }

    /// <summary>Helpers for reading arguments to native functions.</summary>
    internal static class Arguments
    {
        public static IValue[] FromArrayLike(IValue value, Func<IValue, IValue>? convertElement = null)
        {
            if (!PropertyAccess.IsObject(value))
                throw new ScriptException(new ErrorValue("TypeError", "Expected an array-like object"));
            StringValue lengthKey = new("length");
            double length = Realm.Current.IsStandards
                ? Operations.ToIntegerOrInfinity(PropertyAccess.Get(value, lengthKey, value))
                : value[lengthKey].AsDouble();
            if (length > int.MaxValue)
                throw new ScriptException(new ErrorValue("RangeError", "The array-like length is too large"));
            if (double.IsNaN(length) || length <= 0) return [];
            IValue[] result = new IValue[(int)length];
            for (int index = 0; index < result.Length; index++)
            {
                IValue key = Realm.Current.IsStandards
                    ? new StringValue(index.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    : new IntegerValue(index);
                IValue element = PropertyAccess.Get(value, key, value);
                result[index] = convertElement is null ? element : convertElement(element);
            }
            return result;
        }

        public static IValue Get(IReadOnlyList<IValue> arguments, int index) =>
            index < arguments.Count ? arguments[index] : UndefinedValue.Instance;

        public static bool IsMissing(IReadOnlyList<IValue> arguments, int index) => Get(arguments, index) is UndefinedValue;

        public static int Integer(IReadOnlyList<IValue> arguments, int index, int defaultValue) =>
            IsMissing(arguments, index) ? defaultValue : (int)Get(arguments, index).AsLong();

        public static string Text(IReadOnlyList<IValue> arguments, int index, string defaultValue) =>
            IsMissing(arguments, index) ? defaultValue : Get(arguments, index).AsString();

        public static IFunction Function(IReadOnlyList<IValue> arguments, int index, string method) =>
            Get(arguments, index) as IFunction ?? throw new ScriptException(new ErrorValue("TypeError", $"{method} expects a function"));

        /// <summary>
        /// Resolves a JavaScript-style position: negative values count back from the end, and the result is clamped
        /// to <c>0..length</c>.
        /// </summary>
        public static int Position(IReadOnlyList<IValue> arguments, int index, int length, int defaultValue)
        {
            if (IsMissing(arguments, index)) return defaultValue;
            long position = Get(arguments, index).AsLong();
            if (position < 0) position += length;
            return (int)Math.Clamp(position, 0, length);
        }
    }
}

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
                if (members is not null && key is StringValue name && members.TryGetValue(name.Value, out IValue? member)) return member;
                return key switch
                {
                    StringValue { Value: "prototype" } when PrototypeObject is not null => PrototypeObject(),
                    StringValue { Value: "name" } => new StringValue(Name),
                    // Every function has Function.prototype's call, apply and bind.
                    _ => Realm.Current.FunctionPrototype.Get(key, this),
                };
            }
            set => throw new Exception("Functions have no settable properties");
        }

        public IValue Call(IValue thisValue, IEnumerable<IValue> arguments) =>
            implementation(thisValue, arguments as IReadOnlyList<IValue> ?? arguments.ToArray());

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"function {Name}() {{ [native code] }}";
    }

    /// <summary>Helpers for reading arguments to native functions.</summary>
    internal static class Arguments
    {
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

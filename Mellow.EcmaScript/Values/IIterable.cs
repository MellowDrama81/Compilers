using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A value whose items <c>for…of</c>, spread (<c>...value</c>) and array destructuring can step through: lists,
    /// strings, Sets, Maps and generators. A new kind of built-in iterable only needs to implement it; a script makes an
    /// object iterable by giving it a <c>[Symbol.iterator]()</c> method instead (see <see cref="Iteration.Values"/>).
    /// </summary>
    public interface IIterable : IValue
    {
        /// <summary>
        /// The items, in order. They're produced one at a time, so a consumer that stops early (a <c>break</c>, or
        /// destructuring that only needs two) doesn't pay for the rest.
        /// </summary>
        IEnumerable<IValue> Iterate();
    }

    /// <summary>Stepping through values, as <c>for…of</c> and <c>for…in</c> do.</summary>
    public static class Iteration
    {
        /// <summary>
        /// <c>[Symbol.iterator]</c> on a built-in iterable: gives an iterator (<see cref="IteratorValue"/>) over its items,
        /// so scripts can drive one by hand with <c>next()</c>.
        /// </summary>
        public static NativeFunction IteratorMethod { get; } = new NativeFunction("[Symbol.iterator]", (thisValue, args) => thisValue switch
        {
            IIterable iterable => new IteratorValue(iterable.Iterate()),
            // Through a proxy, a list is read by its length and indexes, so the proxy's get trap sees each read.
            ProxyValue { Target: ListValue or StringValue } proxy => new IteratorValue(ReadByIndex(proxy)),
            _ => throw new ScriptException(new ErrorValue("TypeError", "[Symbol.iterator] called on something that isn't iterable")),
        });

        private static IEnumerable<IValue> ReadByIndex(IValue source)
        {
            for (long i = 0; i < source[new StringValue("length")].AsLong(); i++) yield return source[new IntegerValue(i)];
        }

        internal static NativeFunction StringIterator(Realm realm) => new("[Symbol.iterator]", (receiver, _) =>
        {
            using IDisposable scope = realm.Enter();
            if (Operations.IsNullish(receiver))
                throw new ScriptException(new ErrorValue("TypeError", "String iteration requires a receiver"));
            StringValue text = new(receiver.AsString());
            return new IteratorValue(text.Iterate(), IteratorKind.String);
        }) { FunctionRealm = realm };

        /// <summary><c>[Symbol.iterator]</c> on an iterator: the iterator itself, so iterators are iterable too.</summary>
        public static NativeFunction ReturnThis { get; } = new NativeFunction("[Symbol.iterator]", (thisValue, args) => thisValue);

        /// <summary>
        /// The items of an <see cref="IIterable"/>, or of an object with a <c>[Symbol.iterator]()</c> method, which is
        /// called to get an iterator whose <c>next()</c> gives <c>{value, done}</c> objects, as in JavaScript. Anything else
        /// isn't iterable, which is a <c>TypeError</c>, thrown now rather than when the first item is asked for.
        /// </summary>
        /// <param name="source">What to call the value in the error: usually the expression it came from.</param>
        /// <param name="use">What was being done with it, for the error: <c>"spread"</c>, <c>"destructured"</c> and so on.</param>
        public static IEnumerable<IValue> Values(IValue value, object source, string use = "spread") =>
            !Realm.Current.IsStandards && value is IIterable iterable
                ? iterable.Iterate()
                : IteratorMethodOf(value) is IFunction method
                    ? FromIterator(value, method)
                    : throw new ScriptException(new ErrorValue("TypeError", $"{source} is not iterable, so it can't be {use}"));

        /// <summary>Whether <see cref="Values"/> can step through <paramref name="value"/>.</summary>
        public static bool IsIterable(IValue value) =>
            !Realm.Current.IsStandards && value is IIterable || IteratorMethodOf(value) is IFunction;

        private static IValue? IteratorMethodOf(IValue value) =>
            (Realm.Current.IsStandards ? !Operations.IsNullish(value)
                : value is ObjectValue or FunctionValue or ErrorValue or ProxyValue)
                    ? PropertyAccess.Get(value, SymbolValue.Iterator, value) : null;

        /// <summary>
        /// The items a script-defined iterator gives. If the consumer stops early (a <c>break</c>, or destructuring that
        /// needs no more), the iterator's <c>return()</c> method, if it has one, is called, as in JavaScript.
        /// </summary>
        private static IEnumerable<IValue> FromIterator(IValue iterable, IFunction method)
        {
            IValue iterator = method.Call(iterable, Array.Empty<IValue>());
            if (!PropertyAccess.IsObject(iterator))
                throw new ScriptException(new ErrorValue("TypeError", $"Result of the Symbol.iterator method is not an object: {ValueFormatter.FormatNested(iterator)}"));
            if (iterator[new StringValue("next")] is not IFunction next)
                throw new ScriptException(new ErrorValue("TypeError", "The iterator has no next method"));

            // Only an early stop by the consumer closes the iterator: not running out, nor next() itself throwing.
            bool finished = false;
            try
            {
                while (true)
                {
                    finished = true;
                    IValue result = next.Call(iterator, Array.Empty<IValue>());
                    if (!PropertyAccess.IsObject(result))
                        throw new ScriptException(new ErrorValue("TypeError", $"Iterator result {ValueFormatter.FormatNested(result)} is not an object"));
                    if (result[new StringValue("done")].AsBool()) yield break;
                    IValue item = result[new StringValue("value")];
                    finished = false;
                    yield return item;
                }
            }
            finally
            {
                if (!finished && iterator[new StringValue("return")] is IFunction close)
                    close.Call(iterator, Array.Empty<IValue>());
            }
        }

        /// <summary>
        /// The keys <c>for…in</c> visits, as strings: an object's or error's own enumerable properties in
        /// <c>Object.keys</c> order, then its prototype's that it doesn't hide (so a constructor function's
        /// <c>prototype</c> methods, but not a class's methods, which aren't enumerable); a list's or string's indexes. Anything else, <c>null</c> and
        /// <c>undefined</c> included, has none, so the loop doesn't run. As in JavaScript, a property deleted before its
        /// turn is skipped, and one added during the loop isn't visited.
        /// </summary>
        public static IEnumerable<IValue> Keys(IValue value)
        {
            if (Realm.Current.IsStandards) return EnumerateObjectProperties(value);

            switch (value)
            {
                case ObjectValue obj:
                    return ObjectKeys(obj);
                case ProxyValue proxy:
                    return proxy.OwnKeys().Where(key => key is not SymbolValue).Select(KeyString).ToArray();
                case ErrorValue error:
                    return error.OwnProperties.Select(property => property.Key).Where(key => key is not SymbolValue).ToArray()
                        .Where(error.HasOwn).Select(KeyString);
                case ListValue list:
                    return Indexes(() => list.Items.Count, list.Items.Count);
                case Builtins.TypedArrayValue typed:
                    return Indexes(() => typed.Length, typed.Length);
                case StringValue text:
                    return Indexes(() => text.Value.Length, text.Value.Length);
                default:
                    return Array.Empty<IValue>();
            }
        }

        private static IEnumerable<IValue> EnumerateObjectProperties(IValue value)
        {
            if (Operations.IsNullish(value)) yield break;

            HashSet<IValue> visited = new();
            for (IValue current = Conversions.ToObject(value); PropertyAccess.IsObject(current);
                current = PropertyAccess.PrototypeOf(current))
            {
                foreach (IValue key in Reflection.OwnKeys(current, includeHidden: true).ToArray())
                {
                    if (key is not StringValue || visited.Contains(key)) continue;

                    PropertyDescriptor? descriptor = ObjectOperations.GetOwnDescriptor(current, key);
                    if (descriptor is null) continue;

                    visited.Add(key);
                    if (descriptor.Value.Enumerable == true) yield return key;
                }
            }
        }

        private static IEnumerable<IValue> ObjectKeys(ObjectValue obj)
        {
            // Collected first, so changes made by the loop's body don't upset the walk.
            List<(ObjectValue Owner, IValue Key)> keys = new List<(ObjectValue, IValue)>();
            HashSet<string> seen = new HashSet<string>();
            for (IValue current = obj; current is ObjectValue owner; current = owner.Prototype)
            {
                // A hidden key (a class method, say) isn't visited, but still hides the prototype's key of that name.
                foreach ((IValue key, bool enumerable) in owner.AllOwnKeys)
                    if (key is not SymbolValue && seen.Add(KeyString(key).Value) && enumerable) keys.Add((owner, key));
            }

            foreach ((ObjectValue owner, IValue key) in keys)
                if (owner.HasOwn(key)) yield return KeyString(key);
        }

        /// <summary>The indexes below the length the value had at the start, skipping any it has since lost.</summary>
        private static IEnumerable<IValue> Indexes(Func<int> length, int initialLength)
        {
            for (int index = 0; index < initialLength && index < length(); index++)
                yield return new StringValue(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        private static StringValue KeyString(IValue key) => key as StringValue ?? new StringValue(key.ToString() ?? "");
    }
}

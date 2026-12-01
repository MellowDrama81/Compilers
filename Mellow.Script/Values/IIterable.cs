namespace Mellow.Script.Values
{
    /// <summary>
    /// A value whose items <c>for…of</c>, spread (<c>...value</c>) and array destructuring can step through: lists,
    /// strings, Sets and Maps. This is the iterator protocol, so a new kind of iterable only needs to implement it.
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
        /// The items of an <see cref="IIterable"/>. Anything else isn't iterable, which is a <c>TypeError</c>, thrown now
        /// rather than when the first item is asked for.
        /// </summary>
        /// <param name="source">What to call the value in the error: usually the expression it came from.</param>
        /// <param name="use">What was being done with it, for the error: <c>"spread"</c>, <c>"destructured"</c> and so on.</param>
        public static IEnumerable<IValue> Values(IValue value, object source, string use = "spread") =>
            value is IIterable iterable
                ? iterable.Iterate()
                : throw new ScriptException(new ErrorValue("TypeError", $"{source} is not iterable, so it can't be {use}"));

        /// <summary>
        /// The keys <c>for…in</c> visits, as strings: an object's or error's own enumerable properties in
        /// <c>Object.keys</c> order, then its prototype's that it doesn't hide (so a constructor function's
        /// <c>prototype</c> methods, but not a class's methods, which aren't enumerable); a list's or string's indexes. Anything else, <c>null</c> and
        /// <c>undefined</c> included, has none, so the loop doesn't run. As in JavaScript, a property deleted before its
        /// turn is skipped, and one added during the loop isn't visited.
        /// </summary>
        public static IEnumerable<IValue> Keys(IValue value)
        {
            switch (value)
            {
                case ObjectValue obj:
                    return ObjectKeys(obj);
                case ErrorValue error:
                    return error.OwnProperties.Select(property => property.Key).ToArray()
                        .Where(error.HasOwn).Select(KeyString);
                case ListValue list:
                    return Indexes(() => list.Items.Count, list.Items.Count);
                case StringValue text:
                    return Indexes(() => text.Value.Length, text.Value.Length);
                default:
                    return Array.Empty<IValue>();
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
                    if (seen.Add(KeyString(key).Value) && enumerable) keys.Add((owner, key));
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

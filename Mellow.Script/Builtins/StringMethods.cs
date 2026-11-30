using Mellow.Script.Operators;
using Mellow.Script.Values;

namespace Mellow.Script.Builtins
{
    /// <summary>
    /// Built-in methods available on every string: <c>"a,b".split(",")</c>. Strings are immutable, so these all return
    /// new values. They follow JavaScript's semantics unless noted.
    /// </summary>
    public static class StringMethods
    {
        private static readonly Dictionary<string, NativeFunction> methods = new[]
        {
            // Searching. The search text may be a string or a character.
            Method("indexOf", (text, args) =>
                new IntegerValue(text.IndexOf(Search(args), Arguments.Position(args, 1, text.Length, 0), StringComparison.Ordinal))),
            Method("lastIndexOf", (text, args) => new IntegerValue(text.LastIndexOf(Search(args), StringComparison.Ordinal))),
            Method("includes", (text, args) => BooleanValue.From(text.Contains(Search(args), StringComparison.Ordinal))),
            Method("startsWith", (text, args) => BooleanValue.From(text.StartsWith(Search(args), StringComparison.Ordinal))),
            Method("endsWith", (text, args) => BooleanValue.From(text.EndsWith(Search(args), StringComparison.Ordinal))),

            // Extracting
            Method("charAt", (text, args) =>
            {
                int index = Arguments.Integer(args, 0, 0);
                return new StringValue(index >= 0 && index < text.Length ? text[index].ToString() : "");
            }),
            Method("slice", (text, args) =>
            {
                int start = Arguments.Position(args, 0, text.Length, 0);
                int end = Arguments.Position(args, 1, text.Length, text.Length);
                return new StringValue(end > start ? text[start..end] : "");
            }),
            // Unlike slice, substring treats negative positions as 0 and swaps the ends if they're reversed.
            Method("substring", (text, args) =>
            {
                int start = Math.Clamp(Arguments.Integer(args, 0, 0), 0, text.Length);
                int end = Math.Clamp(Arguments.Integer(args, 1, text.Length), 0, text.Length);
                if (start > end) (start, end) = (end, start);
                return new StringValue(text[start..end]);
            }),
            Method("split", (text, args) =>
            {
                if (Arguments.IsMissing(args, 0)) return new ListValue(new IValue[] { new StringValue(text) });
                string separator = Search(args);
                IEnumerable<string> parts = separator.Length == 0
                    ? text.Select(character => character.ToString())
                    : text.Split(separator);
                return new ListValue(parts.Select(part => (IValue)new StringValue(part)));
            }),

            // Transforming
            Method("toUpperCase", (text, args) => new StringValue(text.ToUpperInvariant())),
            Method("toLowerCase", (text, args) => new StringValue(text.ToLowerInvariant())),
            Method("trim", (text, args) => new StringValue(text.Trim())),
            Method("trimStart", (text, args) => new StringValue(text.TrimStart())),
            Method("trimEnd", (text, args) => new StringValue(text.TrimEnd())),
            Method("padStart", (text, args) => new StringValue(Pad(text, args, atStart: true))),
            Method("padEnd", (text, args) => new StringValue(Pad(text, args, atStart: false))),
            Method("repeat", (text, args) =>
            {
                int count = Arguments.Integer(args, 0, 0);
                if (count < 0) throw new Exception("repeat count must not be negative");
                return new StringValue(string.Concat(Enumerable.Repeat(text, count)));
            }),
            // Replaces the first occurrence only, as in JavaScript. Use replaceAll for every occurrence.
            Method("replace", (text, args) =>
            {
                string search = Search(args);
                string replacement = Arguments.Text(args, 1, "undefined");
                int index = text.IndexOf(search, StringComparison.Ordinal);
                return new StringValue(index < 0 ? text : text[..index] + replacement + text[(index + search.Length)..]);
            }),
            Method("replaceAll", (text, args) =>
            {
                string search = Search(args);
                if (search.Length == 0) throw new Exception("replaceAll needs a non-empty search string");
                return new StringValue(text.Replace(search, Arguments.Text(args, 1, "undefined"), StringComparison.Ordinal));
            }),
            Method("concat", (text, args) => new StringValue(text + string.Concat(args.Select(argument => argument.AsString())))),
        }.ToDictionary(method => method.Name);

        /// <summary>The built-in method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> Names => methods.Keys;

        private static NativeFunction Method(string name, Func<string, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation((thisValue as StringValue)?.Value ?? throw new Exception($"{name} called on something that isn't a string"), args));

        private static string Search(IReadOnlyList<IValue> args) => Arguments.Text(args, 0, "undefined");

        private static string Pad(string text, IReadOnlyList<IValue> args, bool atStart)
        {
            int length = Arguments.Integer(args, 0, 0);
            string fill = Arguments.Text(args, 1, " ");
            if (length <= text.Length || fill.Length == 0) return text;

            int needed = length - text.Length;
            string padding = string.Concat(Enumerable.Repeat(fill, needed / fill.Length + 1))[..needed];
            return atStart ? padding + text : text + padding;
        }
    }
}

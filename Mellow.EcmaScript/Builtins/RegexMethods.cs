using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;
using System.Text.RegularExpressions;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>Built-in methods on regular expressions: <c>test</c>, <c>exec</c> and <c>toString</c>.</summary>
    public static class RegexMethods
    {
        private static readonly Dictionary<string, NativeFunction> methods = new[]
        {
            Method("test", (regex, args) => BooleanValue.From(regex.Exec(Input(args)) is not null)),
            Method("exec", (regex, args) =>
            {
                string input = Input(args);
                Match? match = regex.Exec(input);
                return match is null ? NullValue.Instance : regex.MatchArray(match, input);
            }),
            Method("toString", (regex, args) => new StringValue(regex.ToString())),
        }.ToDictionary(method => method.Name);

        /// <summary>The built-in method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> Names => methods.Keys;

        /// <summary>
        /// <c>RegExp(pattern, flags?)</c>. The pattern can be a string or another regular expression (whose flags are
        /// used unless new ones are given). It can be called with or without <c>new</c>.
        /// </summary>
        internal static NativeFunction Constructor { get; } = new NativeFunction("RegExp", (thisValue, args) =>
        {
            IValue pattern = Arguments.Get(args, 0);
            if (pattern is RegexValue existing)
                return new RegexValue(existing.Source, Arguments.IsMissing(args, 1) ? existing.Flags : Arguments.Text(args, 1, ""));
            return new RegexValue(pattern is UndefinedValue ? "(?:)" : pattern.AsString(), Arguments.Text(args, 1, ""));
        }) { InstanceTest = value => value is RegexValue };

        private static string Input(IReadOnlyList<IValue> args) => Arguments.Text(args, 0, "undefined");

        private static NativeFunction Method(string name, Func<RegexValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation(thisValue as RegexValue ?? throw new Exception($"{name} called on something that isn't a regular expression"), args));
    }
}

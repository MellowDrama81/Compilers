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

        internal static void InitializePrototype(ObjectValue prototype)
        {
            (string Name, char Flag)[] flags =
            [
                ("hasIndices", 'd'), ("global", 'g'), ("ignoreCase", 'i'), ("multiline", 'm'),
                ("dotAll", 's'), ("unicode", 'u'), ("unicodeSets", 'v'), ("sticky", 'y'),
            ];
            foreach ((string name, char flag) in flags)
                prototype.DefineAccessor(new StringValue(name), new NativeFunction($"get {name}", (receiver, _) =>
                    receiver is RegexValue regex ? BooleanValue.From(regex.Flags.Contains(flag))
                        : ReferenceEquals(receiver, prototype) ? UndefinedValue.Instance : InvalidReceiver(name)), null, enumerable: false);
            prototype.DefineAccessor(new StringValue("source"), new NativeFunction("get source", (receiver, _) =>
                receiver is RegexValue regex ? new StringValue(regex.Source.Length == 0 ? "(?:)" : regex.Source)
                    : ReferenceEquals(receiver, prototype) ? new StringValue("(?:)") : InvalidReceiver("source")),
                null, enumerable: false);
            prototype.DefineAccessor(new StringValue("flags"), new NativeFunction("get flags", (receiver, _) =>
            {
                if (!PropertyAccess.IsObject(receiver)) return InvalidReceiver("flags");
                return new StringValue(new string(flags.Where(entry => receiver[new StringValue(entry.Name)].AsBool())
                    .Select(entry => entry.Flag).ToArray()));
            }), null, enumerable: false);
            prototype.DefineOwn(SymbolValue.Replace, new NativeFunction("[Symbol.replace]", (receiver, args) =>
            {
                if (receiver is not RegexValue regex) return InvalidReceiver("[Symbol.replace]");
                string text = Arguments.Get(args, 0).AsString();
                IValue replacement = Arguments.Get(args, 1);
                return new StringValue(StringMethods.ReplaceByRegex(text, regex, replacement, all: regex.Global));
            }) { Arity = 2 }, enumerable: false);
        }

        private static IValue InvalidReceiver(string method) =>
            throw new ScriptException(new ErrorValue("TypeError", $"RegExp {method} has an incompatible receiver"));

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
        }) { InstanceTest = value => value is RegexValue, PrototypeObject = () => Realm.Current.RegExpPrototype, Arity = 2 };

        private static string Input(IReadOnlyList<IValue> args) => Arguments.Text(args, 0, "undefined");

        private static NativeFunction Method(string name, Func<RegexValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation(thisValue as RegexValue ?? throw new ScriptException(new ErrorValue("TypeError",
                    $"{name} called on something that isn't a regular expression")), args))
            { Arity = name == "toString" ? 0 : 1 };
    }
}

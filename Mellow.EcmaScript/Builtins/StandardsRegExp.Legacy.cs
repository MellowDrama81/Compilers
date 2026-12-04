using System.Globalization;
using System.Text.RegularExpressions;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsRegExp
{
    private string legacyInput = "";
    private string legacyMatch = "";
    private string legacyLastParen = "";
    private string legacyLeft = "";
    private string legacyRight = "";
    private readonly string?[] legacyCaptures = new string?[9];
    private bool legacyValid = true;

    private void InitializeLegacyProperties(Realm realm)
    {
        ObjectValue constructor = realm.NativeProperties(this);
        Add("input", () => legacyInput, value => legacyInput = value);
        Add("$_", () => legacyInput, value => legacyInput = value);
        Add("lastMatch", () => legacyMatch);
        Add("$&", () => legacyMatch);
        Add("lastParen", () => legacyLastParen);
        Add("$+", () => legacyLastParen);
        Add("leftContext", () => legacyLeft);
        Add("$" + (char)0x60, () => legacyLeft);
        Add("rightContext", () => legacyRight);
        Add("$'", () => legacyRight);
        for (int index = 0; index < legacyCaptures.Length; index++)
        {
            int capture = index;
            Add("$" + (capture + 1).ToString(CultureInfo.InvariantCulture), () => legacyCaptures[capture] ?? "");
        }

        void Add(string name, Func<string> read, Action<string>? write = null)
        {
            NativeFunction get = new NativeFunction("get " + name, (receiver, _) =>
            {
                Validate(receiver);
                return new StringValue(read());
            }).InRealm(realm);
            NativeFunction? set = write is null ? null : new NativeFunction("set " + name, (receiver, args) =>
            {
                Validate(receiver);
                write(Arguments.Get(args, 0).AsString());
                return UndefinedValue.Instance;
            }) { Arity = 1 }.InRealm(realm);
            constructor.DefineAccessor(new StringValue(name), get, set, enumerable: false);
        }

        void Validate(IValue receiver)
        {
            if (!ReferenceEquals(receiver, this) || !legacyValid) InvalidReceiver();
        }
    }

    internal void RecordMatch(RegexValue regex, Match match, string input)
    {
        legacyValid = regex.LegacyFeatures;
        if (!legacyValid) return;
        legacyInput = input;
        legacyMatch = match.Value;
        legacyLeft = input[..match.Index];
        legacyRight = input[(match.Index + match.Length)..];
        legacyLastParen = regex.GroupCount == 0 ? "" : regex.Capture(match, regex.GroupCount).Value;
        for (int index = 0; index < legacyCaptures.Length; index++)
            legacyCaptures[index] = index < regex.GroupCount ? regex.Capture(match, index + 1).Value : null;
    }

    private IValue CompileInPlace(IValue receiver, IReadOnlyList<IValue> args)
    {
        if (receiver is not RegexValue regex || !regex.LegacyFeatures || !ReferenceEquals(regex.OwnerRealm, FunctionRealm))
            return InvalidReceiver();
        IValue pattern = Arguments.Get(args, 0);
        IValue modifiers = Arguments.Get(args, 1);
        if (pattern is RegexValue existing)
        {
            if (modifiers is not UndefinedValue) throw TypeError("Flags must be omitted when compiling a regular expression");
            regex.Recompile(existing.Source, existing.Flags);
        }
        else regex.Recompile(pattern is UndefinedValue ? "" : pattern.AsString(),
            modifiers is UndefinedValue ? "" : modifiers.AsString());
        return regex;
    }
}

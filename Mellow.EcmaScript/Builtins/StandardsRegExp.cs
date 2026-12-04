using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsRegExp : NativeFunction, IConstructor
{
    private static readonly StringValue lastIndex = new("lastIndex");
    private static readonly StringValue flags = new("flags");
    private static readonly StringValue source = new("source");
    private static readonly StringValue zero = new("0");

    internal StandardsRegExp(Realm realm) : base("RegExp", (_, args) => CallRegExp(realm, args))
    {
        FunctionRealm = realm;
        Arity = 2;
        PrototypeObject = () => realm.RegExpPrototype;
    }

    internal void Initialize(Realm realm)
    {
        ObjectValue prototype = realm.RegExpPrototype;
        prototype.DefineOwn(new StringValue("constructor"), this, enumerable: false);
        (string Name, char Flag)[] flagProperties =
        [
            ("hasIndices", 'd'), ("global", 'g'), ("ignoreCase", 'i'), ("multiline", 'm'),
            ("dotAll", 's'), ("unicode", 'u'), ("unicodeSets", 'v'), ("sticky", 'y'),
        ];
        foreach ((string name, char flag) in flagProperties)
            Getter(prototype, new StringValue(name), "get " + name, receiver => receiver is RegexValue expression
                ? BooleanValue.From(expression.Flags.Contains(flag))
                : ReferenceEquals(receiver, prototype) ? UndefinedValue.Instance : InvalidReceiver());
        Getter(prototype, source, "get source", receiver => receiver is RegexValue expression
            ? new StringValue(EscapePattern(expression.Source))
            : ReferenceEquals(receiver, prototype) ? new StringValue("(?:)") : InvalidReceiver());
        Getter(prototype, flags, "get flags", receiver =>
        {
            RequireObject(receiver);
            StringBuilder result = new(flagProperties.Length);
            foreach ((string name, char flag) in flagProperties)
                if (Read(receiver, new StringValue(name)).AsBool()) result.Append(flag);
            return new StringValue(result.ToString());
        });
        Getter(realm.NativeProperties(this), SymbolValue.Species, "get [Symbol.species]", receiver => receiver);
        Method(realm.NativeProperties(this), new StringValue("escape"), "escape", 1, (_, args) => Escape(Arguments.Get(args, 0)));
        Method(prototype, new StringValue("exec"), "exec", 1, (receiver, args) =>
            receiver is RegexValue regex ? BuiltinExec(regex, Arguments.Get(args, 0).AsString()) : InvalidReceiver());
        Method(prototype, new StringValue("test"), "test", 1, (receiver, args) =>
        {
            RequireObject(receiver);
            return BooleanValue.From(Exec(receiver, Arguments.Get(args, 0).AsString()) is not NullValue);
        });
        Method(prototype, new StringValue("toString"), "toString", 0, (receiver, _) =>
        {
            RequireObject(receiver);
            string pattern = Read(receiver, source).AsString();
            return new StringValue($"/{pattern}/{Read(receiver, flags).AsString()}");
        });
        InitializeProtocols(prototype, Method);
        InitializeLegacyProperties(realm);
        Method(prototype, new StringValue("compile"), "compile", 2, CompileInPlace);

        void Getter(ObjectValue obj, IValue key, string name, Func<IValue, IValue> read) =>
            obj.DefineAccessor(key, new NativeFunction(name, (receiver, _) => read(receiver)).InRealm(realm), null, enumerable: false);

        void Method(ObjectValue obj, IValue key, string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> invoke) =>
            obj.DefineOwn(key, new NativeFunction(name, invoke) { Arity = arity }.InRealm(realm), enumerable: false);
    }

    private static IValue CallRegExp(Realm realm, IReadOnlyList<IValue> args)
    {
        using IDisposable scope = realm.Enter();
        StandardsRegExp constructor = realm.IntrinsicRegExpConstructor!;
        IValue pattern = Arguments.Get(args, 0);
        IValue modifiers = Arguments.Get(args, 1);
        bool regular = IsRegExp(pattern);
        if (regular && modifiers is UndefinedValue && ReferenceEquals(Read(pattern, new StringValue("constructor")), constructor))
            return pattern;
        return Create(pattern, modifiers, regular, constructor);
    }

    public IValue Construct(IReadOnlyList<IValue> args, IFunction newTarget)
    {
        using IDisposable scope = FunctionRealm!.Enter();
        IValue pattern = Arguments.Get(args, 0);
        return Create(pattern, Arguments.Get(args, 1), IsRegExp(pattern), newTarget);
    }

    private static RegexValue Create(IValue pattern, IValue modifiers, bool regular, IFunction newTarget)
    {
        IValue expression = pattern;
        if (pattern is RegexValue regex)
        {
            expression = new StringValue(regex.Source);
            if (modifiers is UndefinedValue) modifiers = new StringValue(regex.Flags);
        }
        else if (regular)
        {
            expression = Read(pattern, source);
            if (modifiers is UndefinedValue) modifiers = Read(pattern, flags);
        }
        IValue prototype = Read(newTarget, new StringValue("prototype"));
        if (!PropertyAccess.IsObject(prototype)) prototype = CallOperations.RealmOf(newTarget).RegExpPrototype;
        RegexValue result = new(expression is UndefinedValue ? "" : expression.AsString(),
            modifiers is UndefinedValue ? "" : modifiers.AsString(), prototype);
        if (!ReferenceEquals(newTarget, Realm.Current.IntrinsicRegExpConstructor)) result.DisableLegacyFeatures();
        return result;
    }

    internal static bool IsRegExp(IValue value)
    {
        if (!PropertyAccess.IsObject(value)) return false;
        IValue matcher = Read(value, SymbolValue.Match);
        return matcher is UndefinedValue ? value is RegexValue : matcher.AsBool();
    }

    private static string EscapePattern(string pattern)
    {
        if (pattern.Length == 0) return "(?:)";
        StringBuilder escaped = new(pattern.Length);
        bool afterBackslash = false;
        foreach (char c in pattern)
        {
            string? newline = c switch { '\r' => "r", '\n' => "n", '\u2028' => "u2028", '\u2029' => "u2029", _ => null };
            if (newline is not null)
            {
                if (!afterBackslash) escaped.Append('\\');
                escaped.Append(newline);
            }
            else
            {
                if (c == '/' && !afterBackslash) escaped.Append('\\');
                escaped.Append(c);
            }
            afterBackslash = c == '\\' && !afterBackslash;
        }
        return escaped.ToString();
    }

    private static StringValue Escape(IValue value)
    {
        string text = value switch
        {
            StringValue str => str.Value,
            CharacterValue ch => ch.Value.ToString(),
            _ => throw TypeError("RegExp.escape requires a string"),
        };
        StringBuilder escaped = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (i == 0 && char.IsAsciiLetterOrDigit(c)) Hex(c);
            else if (@"^$\.*+?()[]{}|/".Contains(c)) escaped.Append('\\').Append(c);
            else if (c is '\t' or '\n' or '\v' or '\f' or '\r') escaped.Append('\\').Append(c switch
            {
                '\t' => 't', '\n' => 'n', '\v' => 'v', '\f' => 'f', _ => 'r',
            });
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                escaped.Append(c).Append(text[++i]);
            else if (",-=<>#&!%:;@~'\u0060\"".Contains(c) || Operations.TrimNumericText(c.ToString()).Length == 0 || char.IsSurrogate(c))
                Hex(c);
            else escaped.Append(c);
        }
        return new StringValue(escaped.ToString());

        void Hex(char code) => escaped.Append(code <= 0xFF ? @"\x" : @"\u")
            .Append(((int)code).ToString(code <= 0xFF ? "x2" : "x4", CultureInfo.InvariantCulture));
    }

    private static IValue Exec(IValue regex, string input)
    {
        if (Read(regex, new StringValue("exec")) is IFunction exec)
        {
            IValue result = exec.Call(regex, [new StringValue(input)]);
            if (result is NullValue || PropertyAccess.IsObject(result)) return result;
            throw TypeError("The exec method must return an object or null");
        }
        return regex is RegexValue instance ? BuiltinExec(instance, input) : InvalidReceiver();
    }

    private static IValue BuiltinExec(RegexValue regex, string input) =>
        regex.Exec(input) is { } match ? regex.MatchArray(match, input) : NullValue.Instance;

    private static IValue Read(IValue target, IValue key) => PropertyAccess.Get(target, key, target);
    private static StringValue Key(int index) => new(index.ToString(CultureInfo.InvariantCulture));
    private static long ReadIndex(IValue regex) => Length(Read(regex, lastIndex));
    private static long Length(IValue value) => (long)Math.Clamp(TypedArrayMethods.Integer(value), 0, 9007199254740991d);
    private static void WriteIndex(IValue regex, long value) => Write(regex, lastIndex, new IntegerValue(value));

    private static void Write(IValue target, IValue key, IValue value)
    {
        if (!ObjectOperations.Set(target, key, value, target)) throw TypeError($"Cannot set the '{key}' property");
    }

    private static long Advance(string input, long index, bool unicode) =>
        unicode && index + 1 < input.Length && char.IsSurrogatePair(input, (int)index) ? index + 2 : index + 1;

    private static bool IsUnicode(string modifiers) => modifiers.Contains('u') || modifiers.Contains('v');

    private static void RequireObject(IValue value)
    {
        if (!PropertyAccess.IsObject(value)) InvalidReceiver();
    }

    private static IValue InvalidReceiver() => throw TypeError("RegExp method called with an incompatible receiver");
    private static ScriptException TypeError(string message) => new(new ErrorValue("TypeError", message));
}

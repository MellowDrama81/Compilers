using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsRegExp
{
    private delegate void DefineMethod(ObjectValue target, IValue key, string name, int arity,
        Func<IValue, IReadOnlyList<IValue>, IValue> invoke);

    private void InitializeProtocols(ObjectValue prototype, DefineMethod method)
    {
        method(prototype, SymbolValue.Match, "[Symbol.match]", 1, (receiver, args) => Match(receiver, Arguments.Get(args, 0)));
        method(prototype, SymbolValue.MatchAll, "[Symbol.matchAll]", 1, (receiver, args) => MatchAll(receiver, Arguments.Get(args, 0)));
        method(prototype, SymbolValue.Search, "[Symbol.search]", 1, (receiver, args) => Search(receiver, Arguments.Get(args, 0)));
        method(prototype, SymbolValue.Split, "[Symbol.split]", 2, (receiver, args) => Split(receiver, args));
        method(prototype, SymbolValue.Replace, "[Symbol.replace]", 2, (receiver, args) => Replace(receiver, args));
    }

    private static IValue Match(IValue regex, IValue value)
    {
        RequireObject(regex);
        string input = value.AsString();
        string modifiers = Read(regex, flags).AsString();
        if (!modifiers.Contains('g')) return Exec(regex, input);
        bool unicode = IsUnicode(modifiers);
        WriteIndex(regex, 0);
        List<IValue> matches = [];
        while (Exec(regex, input) is IValue match && match is not NullValue)
        {
            string text = Read(match, zero).AsString();
            matches.Add(new StringValue(text));
            if (text.Length == 0) WriteIndex(regex, Advance(input, ReadIndex(regex), unicode));
        }
        return matches.Count == 0 ? NullValue.Instance : new ListValue(matches);
    }

    private IValue MatchAll(IValue regex, IValue value)
    {
        RequireObject(regex);
        string input = value.AsString();
        IFunction constructor = CallOperations.SpeciesConstructor(regex, this);
        string modifiers = Read(regex, flags).AsString();
        IValue matcher = CallOperations.Construct(constructor, [regex, new StringValue(modifiers)], constructor);
        WriteIndex(matcher, ReadIndex(regex));
        bool global = modifiers.Contains('g');
        bool unicode = IsUnicode(modifiers);
        bool done = false;
        return new IteratorValue(() =>
        {
            if (done) return null;
            IValue match = Exec(matcher, input);
            if (match is NullValue) return null;
            if (!global) done = true;
            else if (Read(match, zero).AsString().Length == 0)
                WriteIndex(matcher, Advance(input, ReadIndex(matcher), unicode));
            return match;
        }, IteratorKind.RegExpString);
    }

    private static IValue Search(IValue regex, IValue value)
    {
        RequireObject(regex);
        string input = value.AsString();
        IValue previous = Read(regex, lastIndex);
        IValue initial = new IntegerValue(0);
        if (!Operations.SameValue(previous, initial)) Write(regex, lastIndex, initial);
        IValue match = Exec(regex, input);
        if (!Operations.SameValue(Read(regex, lastIndex), previous)) Write(regex, lastIndex, previous);
        return match is NullValue ? new IntegerValue(-1) : Read(match, new StringValue("index"));
    }

    private IValue Split(IValue regex, IReadOnlyList<IValue> args)
    {
        RequireObject(regex);
        string input = Arguments.Get(args, 0).AsString();
        IFunction constructor = CallOperations.SpeciesConstructor(regex, this);
        string modifiers = Read(regex, flags).AsString();
        bool unicode = IsUnicode(modifiers);
        IValue splitter = CallOperations.Construct(constructor,
            [regex, new StringValue(modifiers.Contains('y') ? modifiers : modifiers + "y")], constructor);
        uint limit = Arguments.IsMissing(args, 1) ? uint.MaxValue : unchecked((uint)Operations.ToInt32(args[1]));
        List<IValue> result = [];
        if (limit == 0) return new ListValue(result);
        if (input.Length == 0)
            return Exec(splitter, input) is NullValue ? new ListValue([new StringValue(input)]) : new ListValue(result);
        int start = 0;
        int index = 0;
        while (index < input.Length)
        {
            WriteIndex(splitter, index);
            IValue match = Exec(splitter, input);
            int end = match is NullValue ? start : (int)Math.Min(ReadIndex(splitter), input.Length);
            if (end == start)
            {
                index = (int)Advance(input, index, unicode);
                continue;
            }
            result.Add(new StringValue(input[start..index]));
            if (result.Count == limit) return new ListValue(result);
            start = end;
            long length = Length(Read(match, new StringValue("length")));
            for (int capture = 1; capture < length; capture++)
            {
                result.Add(Read(match, Key(capture)));
                if (result.Count == limit) return new ListValue(result);
            }
            index = start;
        }
        result.Add(new StringValue(input[start..]));
        return new ListValue(result);
    }

    private static IValue Replace(IValue regex, IReadOnlyList<IValue> args)
    {
        RequireObject(regex);
        string input = Arguments.Get(args, 0).AsString();
        IValue replacement = Arguments.Get(args, 1);
        if (replacement is not IFunction) replacement = new StringValue(replacement.AsString());
        string modifiers = Read(regex, flags).AsString();
        bool global = modifiers.Contains('g');
        bool unicode = IsUnicode(modifiers);
        if (global) WriteIndex(regex, 0);
        List<IValue> matches = [];
        while (Exec(regex, input) is IValue match && match is not NullValue)
        {
            matches.Add(match);
            if (!global) break;
            if (Read(match, zero).AsString().Length == 0) WriteIndex(regex, Advance(input, ReadIndex(regex), unicode));
        }
        StringBuilder result = new(input.Length);
        long next = 0;
        foreach (IValue match in matches)
        {
            long length = Length(Read(match, new StringValue("length")));
            string matched = Read(match, zero).AsString();
            int position = (int)Math.Clamp(TypedArrayMethods.Integer(Read(match, new StringValue("index"))), 0, input.Length);
            if (length > Array.MaxLength) throw new ScriptException(new ErrorValue("RangeError", "Too many capture groups"));
            IValue[] captures = new IValue[(int)Math.Max(1, length)];
            captures[0] = new StringValue(matched);
            for (int index = 1; index < captures.Length; index++)
            {
                IValue capture = Read(match, Key(index));
                captures[index] = capture is UndefinedValue ? capture : new StringValue(capture.AsString());
            }
            IValue groups = Read(match, new StringValue("groups"));
            if (replacement is not IFunction && groups is not UndefinedValue) groups = Conversions.ToObject(groups);
            string text = RegexValue.Replacement(captures, position, input, groups, replacement);
            if (position < next) continue;
            Operations.RequireStringLength((long)result.Length + (position - next) + text.Length);
            result.Append(input, (int)next, position - (int)next).Append(text);
            next = (long)position + matched.Length;
        }
        if (next < input.Length) result.Append(input, (int)next, input.Length - (int)next);
        return new StringValue(result.ToString());
    }
}

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using static Mellow.EcmaScript.Unicode.RegExpMatcher;

namespace Mellow.EcmaScript.Unicode;

/// <summary>Translates validated ECMAScript patterns to the .NET matching engine.</summary>
internal sealed class RegExpTranslation(string pattern, string flags)
{
    private static readonly RegExpCharacterSet digits = RegExpCharacterSet.Range('0', '9');
    private static readonly RegExpCharacterSet word = new([('0', '9'), ('A', 'Z'), ('_', '_'), ('a', 'z')]);
    private static readonly RegExpCharacterSet spaces = new([(0x9, 0xD), (0x20, 0x20), (0xA0, 0xA0),
        (0x1680, 0x1680), (0x2000, 0x200A), (0x2028, 0x2029), (0x202F, 0x202F), (0x205F, 0x205F),
        (0x3000, 0x3000), (0xFEFF, 0xFEFF)]);
    private static readonly RegExpCharacterSet lineTerminators = new([(0xA, 0xA), (0xD, 0xD), (0x2028, 0x2029)]);
    private readonly bool unicode = flags.Contains('u') || flags.Contains('v');
    private readonly bool unicodeSets = flags.Contains('v');
    private readonly List<string?> captures = [null];
    private int position;
    private int capture;
    private int guard;
    private bool requiresNativeMatcher;

    private int Maximum => unicode ? 0x10FFFF : 0xFFFF;
    private char Current => Peek(0);

    internal (string Pattern, string?[] Names, Func<string, bool>? WholeInputMatcher, RegExpMatcher? Matcher) Translate()
    {
        CollectCaptures();
        Mode mode = new(flags.Contains('i'), flags.Contains('m'), flags.Contains('s'), Backward: false);
        StringBuilder output = new();
        Term root = ReadTerms(output, mode);
        return (output.ToString(), captures.ToArray(), WholeInputMatcher(mode),
            requiresNativeMatcher ? new RegExpMatcher(root, captures.Count, unicode) : null);
    }

    private Func<string, bool>? WholeInputMatcher(Mode mode)
    {
        if (captures.Count != 1 || mode.Multiline || pattern.Length < 3 || pattern[0] != '^' || pattern[^1] != '$') return null;
        position = 1;
        char atom = Take();
        RegExpCharacterSet? set = atom switch
        {
            '[' => ReadClass(mode),
            '\\' when Current is 'p' or 'P' or 'w' or 'W' or 's' or 'S' or 'd' or 'D' => Include(Escape(mode, inClass: false), mode),
            '.' => mode.DotAll ? RegExpCharacterSet.Range(0, Maximum) : lineTerminators.Complement(Maximum),
            _ => null,
        };
        if (set is null || set.HasStrings) return null;
        int minimum = 1;
        int maximum = 1;
        if (Consume('+')) maximum = int.MaxValue;
        else if (Consume('*')) { minimum = 0; maximum = int.MaxValue; }
        else if (Consume('?')) minimum = 0;
        if (position != pattern.Length - 1) return null;
        bool codePoints = unicode;
        return input =>
        {
            int count = 0;
            for (int index = 0; index < input.Length; index++)
            {
                int code = codePoints && char.IsSurrogatePair(input, index) ? char.ConvertToUtf32(input[index], input[++index]) : input[index];
                if (++count > maximum || !set.Contains(code)) return false;
            }
            return count >= minimum;
        };
    }

    private void CollectCaptures()
    {
        int classDepth = 0;
        for (int index = 0; index < pattern.Length; index++)
        {
            char current = pattern[index];
            if (current == '\\')
            {
                index++;
                continue;
            }
            if (current == '[' && (classDepth == 0 || unicodeSets)) classDepth++;
            else if (current == ']' && classDepth > 0) classDepth--;
            else if (current == '(' && classDepth == 0)
            {
                if (index + 1 >= pattern.Length || pattern[index + 1] != '?') captures.Add(null);
                else if (index + 3 < pattern.Length && pattern[index + 2] == '<' && pattern[index + 3] is not ('=' or '!'))
                {
                    int close = pattern.IndexOf('>', index + 3);
                    captures.Add(GroupName(pattern[(index + 3)..close]));
                    index = close;
                }
            }
        }
    }

    private Term ReadTerms(StringBuilder output, Mode mode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        List<Term> sequence = [];
        List<Term> alternatives = [];
        while (position < pattern.Length && Current != ')')
        {
            if (Current == '|')
            {
                position++;
                output.Append('|');
                alternatives.Add(new Sequence(sequence.ToArray()));
                sequence.Clear();
                continue;
            }
            int beginning = output.Length;
            int firstCapture = capture + 1;
            bool nullable = false;
            Term term;
            char current = Take();
            switch (current)
            {
                case '(':
                    term = ReadGroup(output, mode);
                    nullable = true;
                    break;
                case '[':
                    RegExpCharacterSet set = ReadClass(mode);
                    output.Append(set.Pattern(unicode));
                    term = new CharacterClass(set);
                    nullable = set.CanMatchEmpty;
                    break;
                case '\\':
                    output.Append(ReadEscapePattern(mode, out nullable, out term));
                    break;
                case '.':
                    RegExpCharacterSet dot = mode.DotAll ? RegExpCharacterSet.Range(0, Maximum) : lineTerminators.Complement(Maximum);
                    output.Append(dot.Pattern(unicode));
                    term = new CharacterClass(dot);
                    break;
                case '^':
                    output.Append(mode.Multiline ? @"(?:\A|(?<=[\r\n\u2028\u2029]))" : @"\A");
                    term = new Anchor(true, mode.Multiline ? lineTerminators : null);
                    break;
                case '$':
                    output.Append(mode.Multiline ? @"(?:\z|(?=[\r\n\u2028\u2029]))" : @"\z");
                    term = new Anchor(false, mode.Multiline ? lineTerminators : null);
                    break;
                default:
                    RegExpCharacterSet literal = Character(CompleteCodePoint(current), mode);
                    output.Append(literal.Pattern(unicode));
                    term = new CharacterClass(literal);
                    break;
            }
            AppendQuantifier(output, beginning, firstCapture, nullable, mode.Backward, ref term);
            sequence.Add(term);
        }
        Term last = new Sequence(sequence.ToArray());
        if (alternatives.Count == 0) return last;
        alternatives.Add(last);
        return new Choice(alternatives.ToArray());
    }

    private Term ReadGroup(StringBuilder output, Mode mode)
    {
        int groupStart = position - 1;
        int group = 0;
        char assertion = '\0';
        string prefix;
        if (!Consume('?')) prefix = "(?<" + GroupKey(group = ++capture) + ">";
        else if (Consume(':')) prefix = "(?:";
        else if (Current is '=' or '!')
        {
            assertion = Take();
            prefix = "(?" + assertion;
            mode = mode with { Backward = false };
        }
        else if (Consume('<'))
        {
            if (Current is '=' or '!')
            {
                assertion = Take();
                prefix = "(?<" + assertion;
                mode = mode with { Backward = true };
            }
            else
            {
                position = pattern.IndexOf('>', position) + 1;
                prefix = "(?<" + GroupKey(group = ++capture) + ">";
            }
        }
        else
        {
            bool enable = true;
            while (position < pattern.Length && Current != ':')
            {
                char modifier = Take();
                if (modifier == '-') enable = false;
                else mode = modifier switch
                {
                    'i' => mode with { IgnoreCase = enable },
                    'm' => mode with { Multiline = enable },
                    's' => mode with { DotAll = enable },
                    _ => throw new ArgumentException($"Invalid group modifier at {groupStart}"),
                };
            }
            position++;
            prefix = "(?:";
        }
        output.Append(prefix);
        Term body = ReadTerms(output, mode);
        position++;
        output.Append(')');
        if (assertion != '\0') return new Assertion(body, mode.Backward, assertion == '=');
        return group == 0 ? body : new Capture(group, body);
    }

    private void AppendQuantifier(StringBuilder output, int beginning, int firstCapture, bool nullable, bool backwards, ref Term term)
    {
        int start = position;
        int minimum;
        int? maximum;
        if (Current is '?' or '*' or '+')
        {
            char form = Take();
            minimum = form == '+' ? 1 : 0;
            maximum = form == '?' ? 1 : null;
        }
        else if (Consume('{'))
        {
            if (!Count(out minimum))
            {
                position = start;
                return;
            }
            maximum = minimum;
            if (Consume(',')) maximum = Count(out int last) ? last : null;
            if (!Consume('}'))
            {
                position = start;
                return;
            }
        }
        else return;
        bool lazy = Consume('?');
        term = new RegExpMatcher.Repeat(term, minimum, maximum == int.MaxValue ? null : maximum, lazy,
            firstCapture, capture - firstCapture + 1);
        if (!nullable && firstCapture > capture)
        {
            if (minimum == int.MaxValue)
            {
                output.Length = beginning;
                output.Append("(?!)");
            }
            else if (maximum == int.MaxValue) output.Append(Quantifier(minimum, null, lazy));
            else output.Append(pattern, start, position - start);
            return;
        }
        string atom = output.ToString(beginning, output.Length - beginning);
        output.Length = beginning;
        string reset = "";
        if (firstCapture <= capture)
        {
            StringBuilder clear = new("(?>");
            for (int index = firstCapture; index <= capture; index++)
                clear.Append("(?<-").Append(GroupKey(index)).Append(">)*");
            reset = clear.Append(')').ToString();
        }
        string required = minimum == 0 ? "" : Repeat(reset, atom, "", minimum, minimum, lazy: false, backwards);
        int? remaining = maximum - minimum;
        string optional = "";
        if (remaining != 0)
        {
            string enter = reset;
            string leave = "";
            if (nullable)
            {
                string key = "Position" + (++guard).ToString(CultureInfo.InvariantCulture);
                enter += backwards ? $@"(?<=(?<{key}>\A[\s\S]*))" : $@"(?=(?<{key}>[\s\S]*\z))";
                leave = backwards ? $@"(?<!\A\k<{key}>)" : $@"(?!\k<{key}>\z)";
            }
            optional = Repeat(enter, atom, leave, 0, remaining, lazy, backwards);
        }
        output.Append("(?:").Append(backwards ? optional + required : required + optional).Append(')');

        bool Count(out int result)
        {
            int first = position;
            while (char.IsAsciiDigit(Current)) position++;
            if (!int.TryParse(pattern.AsSpan(first, position - first), NumberStyles.None, CultureInfo.InvariantCulture, out result))
                result = int.MaxValue;
            return first != position;
        }
    }

    private static string Repeat(string enter, string atom, string leave, int minimum, int? maximum, bool lazy, bool backwards) =>
        "(?:" + (backwards ? leave + atom + enter : enter + atom + leave) + ")" + Quantifier(minimum, maximum, lazy);

    private static string Quantifier(int minimum, int? maximum, bool lazy)
    {
        string min = minimum.ToString(CultureInfo.InvariantCulture);
        string suffix = minimum == maximum ? "{" + min + "}" :
            "{" + min + "," + maximum?.ToString(CultureInfo.InvariantCulture) + "}";
        return lazy ? suffix + "?" : suffix;
    }

    private string ReadEscapePattern(Mode mode, out bool nullable, out Term term)
    {
        nullable = true;
        char next = Current;
        if (next is 'b' or 'B')
        {
            position++;
            RegExpCharacterSet wordCharacters = Predefined('w', mode);
            term = new Boundary(wordCharacters, next == 'b');
            string symbol = wordCharacters.Pattern(unicode);
            string boundary = $"(?:(?<={symbol})(?!{symbol})|(?<!{symbol})(?={symbol}))";
            return next == 'b' ? boundary : $"(?!{boundary})";
        }
        if (next == 'k' && Peek(1) == '<' && captures.Any(name => name is not null))
        {
            int close = pattern.IndexOf('>', position + 2);
            string name = GroupName(pattern[(position + 2)..close]);
            position = close + 1;
            List<int> groups = [];
            string reference = "";
            for (int group = captures.Count - 1; group > 0; group--)
                if (captures[group] == name)
                {
                    groups.Add(group);
                    reference = ReferencePattern(group, reference);
                }
            groups.Reverse();
            requiresNativeMatcher |= unicode || mode.IgnoreCase;
            term = new Reference(groups.ToArray(), mode.IgnoreCase);
            return reference;
        }
        if (next is >= '1' and <= '9')
        {
            int end = position;
            while (end < pattern.Length && char.IsAsciiDigit(pattern[end])) end++;
            if (int.TryParse(pattern.AsSpan(position, end - position), NumberStyles.None, CultureInfo.InvariantCulture,
                out int group) && group < captures.Count)
            {
                position = end;
                requiresNativeMatcher |= unicode || mode.IgnoreCase;
                term = new Reference([group], mode.IgnoreCase);
                return ReferencePattern(group, "");
            }
        }
        RegExpCharacterSet set = Include(Escape(mode, inClass: false), mode);
        nullable = set.CanMatchEmpty;
        term = new CharacterClass(set);
        return set.Pattern(unicode);
    }

    internal static string GroupKey(int group) => "JS" + group.ToString(CultureInfo.InvariantCulture);

    private static string ReferencePattern(int group, string fallback)
    {
        string key = GroupKey(group);
        string reference = @"\k<" + key + ">";
        return $"(?({key}){reference}|{fallback})";
    }

    private RegExpCharacterSet ReadClass(Mode mode)
    {
        bool inverted = Consume('^');
        RegExpCharacterSet result = Current == ']' ? RegExpCharacterSet.Empty
            : unicodeSets ? ReadSetExpression(mode) : ReadClassUnion(mode);
        position++;
        return inverted ? result.Complement(Maximum) : result;
    }

    private RegExpCharacterSet ReadSetExpression(Mode mode)
    {
        Element first = ClassOperand(mode);
        char operation = Current;
        if (operation is '&' or '-' && Peek(1) == operation)
        {
            RegExpCharacterSet result = Include(first, mode);
            do
            {
                position += 2;
                RegExpCharacterSet next = Include(ClassOperand(mode), mode);
                result = operation == '&' ? result.Intersect(next) : result.Subtract(next, Maximum);
            }
            while (Current == operation && Peek(1) == operation);
            return result;
        }
        return ReadClassUnion(mode, first);
    }

    private RegExpCharacterSet ReadClassUnion(Mode mode, Element? initial = null)
    {
        RegExpCharacterSet result = RegExpCharacterSet.Empty;
        while (initial.HasValue || Current != ']')
        {
            Element first = initial ?? ClassOperand(mode);
            initial = null;
            if (Current == '-' && Peek(1) != ']')
            {
                position++;
                Element last = ClassOperand(mode);
                if (first.CodePoint is int low && last.CodePoint is int high)
                    first = new Element(Fold(RegExpCharacterSet.Range(low, high), mode), null);
                else
                    first = new Element(Include(first, mode).Union(Include(last, mode)).Union(Character('-', mode)), null);
            }
            result = result.Union(Include(first, mode));
        }
        return result;
    }

    private Element ClassOperand(Mode mode)
    {
        char current = Take();
        if (unicodeSets && current == '[') return new Element(ReadClass(mode), null);
        return current == '\\' ? Escape(mode, inClass: true) : new Element(null, CompleteCodePoint(current));
    }

    private Element Escape(Mode mode, bool inClass)
    {
        int beginning = position;
        char kind = Take();
        if (kind is 'w' or 'W' or 's' or 'S' or 'd' or 'D') return new Element(Predefined(kind, mode), null);
        if (unicode && kind is 'p' or 'P')
        {
            int close = pattern.IndexOf('}', position + 1);
            (IEnumerable<(int, int)> ranges, string[] strings) = RegExpUnicodeData.Property(pattern[(position + 1)..close]);
            position = close + 1;
            RegExpCharacterSet set = new(ranges, strings);
            if (kind == 'P' && !unicodeSets) set = set.Complement(Maximum);
            set = Fold(set, mode);
            if (kind == 'P' && unicodeSets) set = set.Complement(Maximum);
            return new Element(set, null);
        }
        if (unicodeSets && kind == 'q') return new Element(ClassStrings(mode), null);
        int code = kind switch
        {
            'b' => 8, 't' => 9, 'n' => 10, 'v' => 11, 'f' => 12, 'r' => 13,
            'x' => TryHex(2, out int hex) ? hex : 'x',
            'u' => ReadUnicodeEscape(),
            'c' => ReadControlEscape(inClass, beginning),
            >= '0' and <= '7' => ReadOctal(kind),
            _ => kind,
        };
        return new Element(null, code);
    }

    private RegExpCharacterSet ClassStrings(Mode mode)
    {
        position++;
        List<(int, int)> single = [];
        List<string> multiple = [];
        do
        {
            List<int> points = [];
            while (Current is not ('|' or '}'))
                points.Add(ClassOperand(mode).CodePoint!.Value);
            if (points.Count == 1) single.Add((points[0], points[0]));
            else if (!points.Zip(points.Skip(1)).Any(pair =>
                pair.First is >= 0xD800 and <= 0xDBFF && pair.Second is >= 0xDC00 and <= 0xDFFF))
                // A high and low surrogate cannot occur as separate adjacent input code points.
                multiple.Add(string.Concat(points.Select(code => code <= 0xFFFF ? ((char)code).ToString() : char.ConvertFromUtf32(code))));
        }
        while (Consume('|'));
        position++;
        return Fold(new RegExpCharacterSet(single, multiple), mode);
    }

    private RegExpCharacterSet Predefined(char kind, Mode mode)
    {
        RegExpCharacterSet set = char.ToLowerInvariant(kind) switch
        {
            'd' => digits, 's' => spaces, _ => unicode ? Fold(word, mode) : word,
        };
        return char.IsAsciiLetterUpper(kind) ? set.Complement(Maximum) : set;
    }

    private RegExpCharacterSet Character(int code, Mode mode) => Fold(RegExpCharacterSet.Range(code, code), mode);

    private RegExpCharacterSet Include(Element element, Mode mode) => element.Set ?? Character(element.CodePoint!.Value, mode);

    private RegExpCharacterSet Fold(RegExpCharacterSet set, Mode mode) => mode.IgnoreCase ? set.Fold(unicode) : set;

    private int CompleteCodePoint(char first)
    {
        if (unicode && char.IsHighSurrogate(first) && char.IsLowSurrogate(Current))
            return char.ConvertToUtf32(first, Take());
        return first;
    }

    private int ReadUnicodeEscape()
    {
        if (unicode && Consume('{'))
        {
            int close = pattern.IndexOf('}', position);
            int scalar = int.Parse(pattern.AsSpan(position, close - position), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            position = close + 1;
            return scalar;
        }
        if (!TryHex(4, out int code)) return 'u';
        if (unicode && char.IsHighSurrogate((char)code) && Current == '\\' && Peek(1) == 'u')
        {
            int saved = position;
            position += 2;
            if (TryHex(4, out int low) && char.IsLowSurrogate((char)low))
                return char.ConvertToUtf32((char)code, (char)low);
            position = saved;
        }
        return code;
    }

    private bool TryHex(int digits, out int code)
    {
        code = 0;
        if (position + digits > pattern.Length ||
            !int.TryParse(pattern.AsSpan(position, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code)) return false;
        position += digits;
        return true;
    }

    private int ReadControlEscape(bool inClass, int beginning)
    {
        if (char.IsAsciiLetter(Current) || inClass && (char.IsAsciiDigit(Current) || Current == '_')) return Take() & 31;
        position = beginning;
        return '\\';
    }

    private int ReadOctal(char first)
    {
        int value = first - '0';
        if (unicode) return value;
        if (Current is >= '0' and <= '7') value = value * 8 + Take() - '0';
        if (first <= '3' && Current is >= '0' and <= '7') value = value * 8 + Take() - '0';
        return value;
    }

    private static string GroupName(string name)
    {
        if (!name.Contains('\\')) return name;
        StringBuilder text = new();
        for (int index = 0; index < name.Length; index++)
        {
            if (name[index] != '\\')
            {
                text.Append(name[index]);
                continue;
            }
            index += 2;
            bool braced = name[index] == '{';
            int start = braced ? index + 1 : index;
            int end = braced ? name.IndexOf('}', start) : start + 4;
            int code = int.Parse(name.AsSpan(start, end - start), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            text.Append(code <= 0xFFFF ? ((char)code).ToString() : char.ConvertFromUtf32(code));
            index = braced ? end : end - 1;
        }
        return text.ToString();
    }

    private char Peek(int ahead) => position + ahead < pattern.Length ? pattern[position + ahead] : '\0';
    private char Take() => pattern[position++];
    private bool Consume(char value)
    {
        if (Current != value || position == pattern.Length) return false;
        position++;
        return true;
    }

    private readonly record struct Mode(bool IgnoreCase, bool Multiline, bool DotAll, bool Backward);
    private readonly record struct Element(RegExpCharacterSet? Set, int? CodePoint);
}

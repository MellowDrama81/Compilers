using System.Runtime.CompilerServices;
using System.Text;

namespace Mellow.Script.Syntax;

// The RegExp pattern grammar runs after the lexical goal has identified the literal and its flags.
internal sealed partial class RegexPattern(SourceText source, int start, int end, bool unicode, bool unicodeSets,
    bool namedReferences)
{
    private const string SyntaxCharacters = @"^$\.*+?()[]{}|";

    private int offset = start;
    private int captureCount;
    private int greatestReference;
    private int greatestReferenceOffset;
    private readonly List<(string Name, int Offset)> references = new();

    public static void Validate(SourceText source, int start, int end, bool unicode, bool unicodeSets)
    {
        RegexPattern pattern = new(source, start, end, unicode, unicodeSets, namedReferences: unicode);
        bool named = pattern.ReadPattern();
        if (!unicode && named)
            new RegexPattern(source, start, end, unicode, unicodeSets, namedReferences: true).ReadPattern();
    }

    private bool ReadPattern()
    {
        Dictionary<string, int> names = ReadDisjunction();
        if (offset != end) throw Error("Unmatched ')' in regular expression", offset);
        if (greatestReference > captureCount)
            throw Error("Regular expression backreference has no capture group", greatestReferenceOffset);
        foreach ((string name, int reference) in references)
            if (!names.ContainsKey(name))
                throw Error("Regular expression backreference has no named capture group", reference);
        return names.Count != 0;
    }

    private Dictionary<string, int> ReadDisjunction()
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Dictionary<string, int> names = new(StringComparer.Ordinal);
        do
        {
            Dictionary<string, int> alternative = new(StringComparer.Ordinal);
            while (offset < end && Peek() is not ('|' or ')')) ReadTerm(alternative);
            foreach ((string name, int location) in alternative) names.TryAdd(name, location);
        }
        while (Consume('|'));
        return names;
    }

    private void ReadTerm(Dictionary<string, int> names)
    {
        int beginning = offset;
        if (ReadQuantifier()) throw Error("Regular expression quantifier has no preceding atom", beginning);

        bool quantifiable = true;
        char current = source.Text[offset++];
        switch (current)
        {
            case '^' or '$':
                quantifiable = false;
                break;
            case '(':
                quantifiable = ReadGroup(names, beginning);
                break;
            case '[':
                ReadCharacterClass(beginning);
                break;
            case '\\':
                if (Peek() is 'b' or 'B')
                {
                    offset++;
                    quantifiable = false;
                }
                else ReadEscape(inClass: false, beginning);
                break;
            case ']' or '{' or '}' when unicode:
                throw Error("Unescaped syntax character in Unicode regular expression", beginning);
            default:
                ReadTrailSurrogate(current, unicode);
                break;
        }
        int quantifier = offset;
        if (ReadQuantifier() && !quantifiable)
            throw Error("Regular expression assertion cannot be quantified", quantifier);
    }

    private bool ReadGroup(Dictionary<string, int> names, int beginning)
    {
        bool quantifiable = true;
        if (!Consume('?')) captureCount++;
        else if (Consume('=') || Consume('!')) quantifiable = !unicode;
        else if (Peek() == '<')
        {
            if (Peek(1) is '=' or '!')
            {
                offset += 2;
                quantifiable = false;
            }
            else
            {
                captureCount++;
                AddName(names, ReadGroupName(), beginning);
            }
        }
        else ReadModifiers();

        foreach ((string name, int location) in ReadDisjunction()) AddName(names, name, location);
        Require(')', "Unterminated group in regular expression");
        return quantifiable;
    }

    private void AddName(Dictionary<string, int> names, string name, int location)
    {
        if (!names.TryAdd(name, location))
            throw Error("Duplicate regular expression capture name in the same alternative", location);
    }

    private void ReadModifiers()
    {
        int beginning = offset;
        int modifiers = ReadModifierList(0);
        bool remove = Consume('-');
        if (remove && ReadModifierList(modifiers) == 0)
            throw Error("Expected regular expression modifiers", beginning);
        Require(':', "Invalid regular expression group");
    }

    private int ReadModifierList(int previous)
    {
        int modifiers = 0;
        while (Peek() is 'i' or 'm' or 's')
        {
            int bit = 1 << "ims".IndexOf(source.Text[offset]);
            if (((modifiers | previous) & bit) != 0)
                throw Error("Duplicate regular expression modifier", offset);
            modifiers |= bit;
            offset++;
        }
        return modifiers | previous;
    }

    private string ReadGroupName()
    {
        Require('<', "Expected regular expression capture name");
        StringBuilder name = new();
        while (offset < end && Peek() != '>')
        {
            int beginning = offset;
            int point;
            if (Consume('\\'))
            {
                if (!Consume('u') || !TryReadUnicodeEscape(combineSurrogates: true, out point))
                    throw Error("Invalid escape in regular expression capture name", beginning);
            }
            else point = ReadCodePoint(combineSurrogates: true);
            bool valid = point is '$' or '_' || (name.Length == 0
                ? UnicodeIdentifiers.IsStart(point)
                : point is 0x200C or 0x200D || UnicodeIdentifiers.IsContinue(point));
            if (!valid) throw Error("Invalid regular expression capture name", beginning);
            name.Append(char.ConvertFromUtf32(point));
        }
        if (name.Length == 0) throw Error("Empty regular expression capture name", offset);
        Require('>', "Unterminated regular expression capture name");
        return name.ToString();
    }

    private bool ReadQuantifier()
    {
        if (Peek() is '*' or '+' or '?') offset++;
        else
        {
            int beginning = offset;
            if (!Consume('{')) return false;
            int minimum = offset;
            while (char.IsAsciiDigit(Peek())) offset++;
            int minimumEnd = offset;
            if (minimum == minimumEnd)
            {
                offset = beginning;
                return false;
            }

            int maximum = offset;
            if (Consume(','))
            {
                maximum = offset;
                while (char.IsAsciiDigit(Peek())) offset++;
            }
            int maximumEnd = offset;
            if (!Consume('}'))
            {
                offset = beginning;
                return false;
            }
            if (maximum != maximumEnd && CompareNumbers(source.Text.AsSpan(minimum, minimumEnd - minimum),
                source.Text.AsSpan(maximum, maximumEnd - maximum)) > 0)
                throw Error("Regular expression quantifier range is reversed", beginning);
        }
        Consume('?');
        return true;
    }

    private static int CompareNumbers(ReadOnlySpan<char> first, ReadOnlySpan<char> second)
    {
        first = first.TrimStart('0');
        second = second.TrimStart('0');
        return first.Length == second.Length ? first.SequenceCompareTo(second) : first.Length.CompareTo(second.Length);
    }

    private readonly record struct ClassElement(int Character, bool MayContainStrings = false)
    {
        public bool IsCharacter => Character >= 0;
    }

    private ClassElement ReadEscape(bool inClass, int beginning)
    {
        if (offset == end) throw Error("Unterminated regular expression escape", beginning);
        char kind = source.Text[offset++];
        switch (kind)
        {
            case 'd' or 'D' or 's' or 'S' or 'w' or 'W':
                return new(-1);
            case 'p' or 'P' when unicode:
                return ReadPropertyEscape(kind == 'P', beginning);
            case 'q' when inClass && unicodeSets:
                return new(-1, ReadClassStringDisjunction());
            case 'b' when inClass:
                return new('\b');
            case 't': return new('\t');
            case 'f': return new('\f');
            case 'n': return new('\n');
            case 'r': return new('\r');
            case 'v': return new('\v');
            case 'c':
                if (char.IsAsciiLetter(Peek()) || !unicode && inClass && (char.IsAsciiDigit(Peek()) || Peek() == '_'))
                    return new(source.Text[offset++] % 32);
                if (unicode) throw Error("Invalid control escape in Unicode regular expression", beginning);
                offset--;
                return new('\\');
            case 'x':
                if (TryReadHex(2, out int hex)) return new(hex);
                if (unicode) throw Error("Invalid hexadecimal escape in regular expression", beginning);
                return new('x');
            case 'u':
                if (TryReadUnicodeEscape(unicode, out int point)) return new(point);
                if (unicode) throw Error("Invalid Unicode escape in regular expression", beginning);
                return new('u');
            case 'k' when namedReferences:
                if (inClass) throw Error("Named backreference cannot occur within a character class", beginning);
                references.Add((ReadGroupName(), beginning));
                return new(-1);
            case '0' when !char.IsAsciiDigit(Peek()):
                return new(0);
            case >= '0' and <= '9':
                return ReadNumericEscape(kind, inClass, beginning);
            default:
                if (unicode && !SyntaxCharacters.Contains(kind) && kind != '/' &&
                    !(inClass && (kind == '-' || unicodeSets && ClassSetPunctuators.Contains(kind))))
                    throw Error("Invalid identity escape in Unicode regular expression", beginning);
                return new(ReadTrailSurrogate(kind, unicode));
        }
    }

    private ClassElement ReadNumericEscape(char first, bool inClass, int beginning)
    {
        if (unicode)
        {
            if (inClass || first == '0') throw Error("Invalid numeric escape in Unicode regular expression", beginning);
            int number = first - '0';
            while (char.IsAsciiDigit(Peek()))
            {
                int digit = source.Text[offset++] - '0';
                number = (int)Math.Min((long)number * 10 + digit, int.MaxValue);
            }
            if (number > greatestReference)
            {
                greatestReference = number;
                greatestReferenceOffset = beginning;
            }
            return new(-1);
        }

        if (first is '8' or '9') return new(first);
        int octal = first - '0';
        if (Peek() is >= '0' and <= '7')
        {
            octal = octal * 8 + source.Text[offset++] - '0';
            if (first <= '3' && Peek() is >= '0' and <= '7')
                octal = octal * 8 + source.Text[offset++] - '0';
        }
        return new(octal);
    }

    private bool TryReadUnicodeEscape(bool combineSurrogates, out int point)
    {
        if (combineSurrogates && Consume('{'))
        {
            int digits = offset;
            point = 0;
            for (int value = HexValue(Peek()); value >= 0; value = HexValue(Peek()))
            {
                if (point > 0x10FFFF / 16) throw Error("Unicode code point is out of range", offset);
                point = point * 16 + value;
                offset++;
            }
            return offset != digits && point <= 0x10FFFF && Consume('}');
        }
        if (!TryReadHex(4, out point)) return false;
        if (!combineSurrogates || point is < 0xD800 or > 0xDBFF || Peek() != '\\' || Peek(1) != 'u') return true;
        int saved = offset;
        offset += 2;
        if (TryReadHex(4, out int trail) && trail is >= 0xDC00 and <= 0xDFFF)
            point = char.ConvertToUtf32((char)point, (char)trail);
        else offset = saved;
        return true;
    }

    private bool TryReadHex(int digits, out int value)
    {
        value = 0;
        for (int index = 0; index < digits; index++)
        {
            int digit = HexValue(Peek(index));
            if (digit < 0) return false;
            value = value * 16 + digit;
        }
        offset += digits;
        return true;
    }

    private static int HexValue(char digit) => digit switch
    {
        >= '0' and <= '9' => digit - '0',
        >= 'A' and <= 'F' => digit - 'A' + 10,
        >= 'a' and <= 'f' => digit - 'a' + 10,
        _ => -1,
    };

    private int ReadCodePoint(bool combineSurrogates) => ReadTrailSurrogate(source.Text[offset++], combineSurrogates);

    private int ReadTrailSurrogate(char first, bool combineSurrogates)
        => combineSurrogates && char.IsHighSurrogate(first) && char.IsLowSurrogate(Peek())
            ? char.ConvertToUtf32(first, source.Text[offset++]) : first;

    private char Peek(int ahead = 0) => offset + ahead < end ? source.Text[offset + ahead] : '\0';

    private bool Consume(char expected)
    {
        if (Peek() != expected || offset == end) return false;
        offset++;
        return true;
    }

    private void Require(char expected, string message)
    {
        if (!Consume(expected)) throw Error(message, offset);
    }

    private EcmaSyntaxException Error(string message, int position) =>
        new(message, source.Span(position, Math.Min(position + 1, source.Text.Length)));
}

using System.Text;
using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal sealed partial class EcmaLexicalReader
{
    private static readonly DelimitedTextRule Template = new('`', '\\', "${", NormalizeLineEndings: true);

    internal Token ReadString(char delimiter)
    {
        int start = Offset;
        TokenFlags flags = TokenFlags.None;
        var (value, _) = ReadDelimitedText(new DelimitedTextRule(delimiter, '\\', Forbidden: ch => ch is '\r' or '\n'),
            ReadStringEscape, ref flags, position => Error("Unterminated string literal", position));
        return new Token(TokenKind.String, start, Offset, flags, value);
    }

    internal Token ReadTemplate(bool continuation)
    {
        int start = Offset;
        TokenFlags flags = TokenFlags.None;
        var (value, substitution) = ReadDelimitedText(Template, ReadTemplateEscape, ref flags,
            position => Error("Unterminated template", position));
        TokenKind kind = (continuation, substitution) switch
        {
            (true, true) => TokenKind.TemplateMiddle,
            (true, false) => TokenKind.TemplateTail,
            (false, true) => TokenKind.TemplateHead,
            _ => TokenKind.NoSubstitutionTemplate,
        };
        return new Token(kind, start, Offset, flags, (flags & TokenFlags.InvalidTemplateEscape) == 0 ? value : null);
    }

    private void ReadStringEscape(StringBuilder value, ref TokenFlags flags, int position)
    {
        if (!ReadEscape(value, ref flags, template: false)) throw Error("Invalid escape sequence", position);
    }

    private void ReadTemplateEscape(StringBuilder value, ref TokenFlags flags, int position)
    {
        if (!ReadEscape(value, ref flags, template: true)) flags |= TokenFlags.InvalidTemplateEscape;
    }

    private bool ReadEscape(StringBuilder value, ref TokenFlags flags, bool template)
    {
        flags |= TokenFlags.ContainsEscape;
        if (Offset == Text.Length) return false;
        char escape = Text[Offset++];
        switch (escape)
        {
            case '\r':
                if (At(Offset) == '\n') Offset++;
                return true;
            case '\n' or '\u2028' or '\u2029':
                return true;
            case 'u':
                if (!ReadUnicodeEscape(out int scalar)) return false;
                if (scalar <= char.MaxValue) value.Append((char)scalar);
                else value.Append(char.ConvertFromUtf32(scalar));
                return true;
            case 'x':
                if (!ReadHexDigits(2, out int codeUnit)) return false;
                value.Append((char)codeUnit);
                return true;
            case '0' when !IsDigit(At(Offset)):
                value.Append('\0');
                return true;
            case >= '0' and <= '9':
                if (template) return false;
                flags |= TokenFlags.LegacySyntax;
                if (escape >= '8')
                {
                    value.Append(escape);
                    return true;
                }
                int octal = escape - '0';
                int maximumDigits = octal < 4 ? 3 : 2;
                for (int count = 1; count < maximumDigits && At(Offset) is >= '0' and <= '7'; count++)
                    octal = octal * 8 + Text[Offset++] - '0';
                value.Append((char)octal);
                return true;
            default:
                value.Append(escape switch
                {
                    'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t', 'v' => '\v',
                    _ => escape,
                });
                return true;
        }
    }

    private bool ReadUnicodeEscape(out int scalar)
    {
        if (At(Offset) != '{') return ReadHexDigits(4, out scalar);
        int start = ++Offset;
        scalar = 0;
        while (DigitValue(At(Offset)) < 16)
        {
            int digit = DigitValue(Text[Offset++]);
            if (scalar <= 0x10ffff) scalar = scalar * 16 + digit;
        }
        if (Offset == start || At(Offset) != '}' || scalar > 0x10ffff) return false;
        Offset++;
        return true;
    }

    private bool ReadHexDigits(int count, out int value) => TryReadFixedDigits(16, count, out value);

    internal Token ReadRegularExpression()
    {
        int start = Offset;
        int patternEnd = ReadPatternEnd('/', '\\', '[', ']', SourceText.IsLineTerminator,
            position => Error("Unterminated regular expression literal", position));
        int flags = ReadRegularExpressionFlags();
        bool unicodeSets = (flags & (1 << 6)) != 0;
        bool unicode = unicodeSets || (flags & (1 << 5)) != 0;
        RegexPattern.Validate(Source, start + 1, patternEnd, unicode, unicodeSets);
        return new Token(TokenKind.RegularExpression, start, Offset);
    }

    private int ReadRegularExpressionFlags()
    {
        const string available = "dgimsuvy";
        int flags = 0;
        while (Offset < Text.Length)
        {
            if (Text[Offset] == '\\') throw Error("Regular expression flags cannot contain escapes", Offset);
            if (!Rune.TryGetRuneAt(Text, Offset, out Rune rune) || !IsIdentifierPart(rune)) break;
            int index = rune.IsAscii ? available.IndexOf((char)rune.Value) : -1;
            int bit = index < 0 ? 0 : 1 << index;
            if (bit == 0 || (flags & bit) != 0 ||
                rune.Value == 'u' && (flags & (1 << 6)) != 0 ||
                rune.Value == 'v' && (flags & (1 << 5)) != 0)
                throw Error("Invalid regular expression flags", Offset);
            flags |= bit;
            Offset += rune.Utf16SequenceLength;
        }
        return flags;
    }
}

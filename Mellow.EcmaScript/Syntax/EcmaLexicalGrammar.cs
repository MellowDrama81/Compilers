using System.Text;
using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal static class EcmaLexicalGrammar
{
    private static readonly LexicalRule<EcmaLexicalReader, Token>[] Rules =
    [
        new((input, _) => input.At(input.Offset) is '\'' or '"', input => input.ReadString(input.At(input.Offset))),
        new((input, _) => input.At(input.Offset) == '\u0060', input => input.ReadTemplate(continuation: false)),
        new((input, goal) => input.At(input.Offset) == '}' && (goal & (int)LexicalGoal.TemplateTail) != 0,
            input => input.ReadTemplate(continuation: true)),
        new((input, goal) => input.At(input.Offset) == '/' && (goal & (int)LexicalGoal.RegularExpression) != 0,
            input => input.ReadRegularExpression()),
        new((input, _) => input.At(input.Offset) == '#', input => input.ReadIdentifier(isPrivate: true)),
        new((input, _) => input.At(input.Offset) == '\\', input => input.ReadIdentifier(isPrivate: false)),
        new((input, _) => EcmaLexicalReader.IsDigit(input.At(input.Offset)) ||
            input.At(input.Offset) == '.' && EcmaLexicalReader.IsDigit(input.At(input.Offset + 1)),
            input => input.ReadNumber()),
        new((input, _) => Rune.TryGetRuneAt(input.Text, input.Offset, out Rune rune) && EcmaLexicalReader.IsIdentifierStart(rune),
            input => input.ReadIdentifier(isPrivate: false)),
        new((_, _) => true, input => input.ReadPunctuator()),
    ];

    private static readonly Tokenizer<EcmaLexicalReader, Token>[] Tokenizers =
    [
        CreateTokenizer(annexB: false, hashbang: false),
        CreateTokenizer(annexB: false, hashbang: true),
        CreateTokenizer(annexB: true, hashbang: false),
        CreateTokenizer(annexB: true, hashbang: true),
    ];

    public static Func<int, int, Token> Bind(SourceText source, bool annexB, bool hashbang = true, bool initialLineStart = true)
    {
        var reader = new EcmaLexicalReader(source);
        var tokenizer = Tokenizers[(annexB ? 2 : 0) + (hashbang ? 1 : 0)];
        return (offset, goal) =>
        {
            reader.Offset = offset;
            return tokenizer.Read(reader, goal, initialLineStart);
        };
    }

    private static Tokenizer<EcmaLexicalReader, Token> CreateTokenizer(bool annexB, bool hashbang)
    {
        List<CommentRule> comments = [new("//"), new("/*", "*/")];
        if (hashbang) comments.Add(new CommentRule("#!", OnlyAtStart: true));
        if (annexB)
        {
            comments.Add(new CommentRule("<!--"));
            comments.Add(new CommentRule("-->", OnlyAtLineStart: true));
        }
        return new Tokenizer<EcmaLexicalReader, Token>(Rules, EcmaLexicalReader.IsWhiteSpace, SourceText.IsLineTerminator,
            comments.ToArray(), input => new Token(TokenKind.EndOfFile, input.Offset, input.Offset),
            token => token with { Flags = token.Flags | TokenFlags.LineBreakBefore },
            (input, message, position) => input.Error(message, position));
    }
}

internal sealed partial class EcmaLexicalReader(SourceText source) : LexicalReader(source.Text, 0)
{
    private SourceText Source { get; } = source;

    internal static bool IsWhiteSpace(char value) => value is
        '\t' or '\v' or '\f' or ' ' or '\u00a0' or '\u1680' or >= '\u2000' and <= '\u200a' or
        '\u202f' or '\u205f' or '\u3000' or '\ufeff';

    internal static bool IsDigit(char value) => value is >= '0' and <= '9';

    internal static bool IsIdentifierStart(Rune rune) => rune.Value is '$' or '_' || UnicodeIdentifiers.IsStart(rune.Value);
    private static bool IsIdentifierPart(Rune rune) => rune.Value is '$' or '_' or 0x200c or 0x200d ||
        UnicodeIdentifiers.IsContinue(rune.Value);

    internal Token ReadIdentifier(bool isPrivate)
    {
        int start = Offset;
        if (isPrivate) Offset++;
        int nameStart = Offset;
        string name = ReadIdentifier(IsIdentifierStart, IsIdentifierPart, '\\', ReadIdentifierEscape,
            escape => Error("Invalid Unicode escape in identifier", escape), out bool escaped);
        if (Offset == nameStart) throw Error("Expected an identifier", start);
        return new Token(isPrivate ? TokenKind.PrivateIdentifier : TokenKind.Identifier, start, Offset,
            escaped ? TokenFlags.ContainsEscape : TokenFlags.None, name);
    }

    private Rune ReadIdentifierEscape(int escape)
    {
        if (At(Offset) != 'u') throw Error("Expected a Unicode escape in identifier", escape);
        Offset++;
        if (!ReadUnicodeEscape(out int scalar) || !Rune.TryCreate(scalar, out Rune rune))
            throw Error("Invalid Unicode escape in identifier", escape);
        return rune;
    }

    internal Token ReadNumber()
    {
        int start = Offset;
        TokenFlags flags = TokenFlags.None;
        bool integer = true;
        char first = Text[Offset++];
        if (first == '.')
        {
            ReadDigits(10);
            integer = false;
        }
        else if (first == '0' && At(Offset) is 'x' or 'X' or 'o' or 'O' or 'b' or 'B')
        {
            int radix = char.ToLowerInvariant(Text[Offset++]) switch { 'x' => 16, 'o' => 8, _ => 2 };
            ReadDigits(radix);
            return FinishNumber(start, integer, flags);
        }
        else if (first == '0' && IsDigit(At(Offset)))
        {
            bool octal = true;
            while (IsDigit(At(Offset))) octal &= Text[Offset++] <= '7';
            flags = TokenFlags.LegacySyntax;
            if (octal) return FinishNumber(start, integer, flags | TokenFlags.LegacyOctalInteger);
        }
        else
        {
            if (first == '0' && At(Offset) == '_') throw Error("Invalid numeric separator", Offset);
            // The first digit is already read.
            ReadDigits(10, hasDigit: true);
        }

        if (integer && At(Offset) == '.')
        {
            Offset++;
            if (IsDigit(At(Offset))) ReadDigits(10);
            integer = false;
        }
        if (At(Offset) is 'e' or 'E')
        {
            Offset++;
            if (At(Offset) is '+' or '-') Offset++;
            ReadDigits(10);
            integer = false;
        }
        return FinishNumber(start, integer, flags);
    }

    private Token FinishNumber(int start, bool integer, TokenFlags flags)
    {
        TokenKind kind = TokenKind.Number;
        if (At(Offset) == 'n' && integer && flags == TokenFlags.None)
        {
            Offset++;
            kind = TokenKind.BigInt;
        }
        if (IsDigit(At(Offset)) || At(Offset) == '\\' ||
            Offset < Text.Length && Rune.TryGetRuneAt(Text, Offset, out Rune rune) && IsIdentifierStart(rune))
            throw Error("Invalid character after numeric literal", Offset);
        return new Token(kind, start, Offset, flags);
    }

    private void ReadDigits(int radix, bool hasDigit = false)
    {
        if (!TryReadDigits(radix, '_', hasDigit, out bool invalidSeparator))
            throw Error(invalidSeparator ? "Invalid numeric separator" : "Expected a digit", Offset);
    }

    internal EcmaSyntaxException Error(string message, int index) =>
        new EcmaSyntaxException(message, Source.Span(index, Math.Min(index + 1, Text.Length)));
}

using System.Text;

namespace Mellow.Compilers;

/// <summary>A cursor over the original source for lexical productions.</summary>
public class LexicalReader(string text, int offset)
{
    public string Text { get; } = text;
    public int Offset { get; set; } = offset;
    public char At(int index) => index < Text.Length ? Text[index] : '\0';
    public bool Matches(string value) => Text.AsSpan(Offset).StartsWith(value, StringComparison.Ordinal);

    public string? ReadLiteral(IReadOnlyList<string> literals)
    {
        string? match = null;
        // Indexed rather than foreach: an interface enumerator would allocate for every token read.
        for (int index = 0; index < literals.Count; index++)
        {
            string literal = literals[index];
            if ((match is null || literal.Length > match.Length) && Matches(literal)) match = literal;
        }
        if (match is not null) Offset += match.Length;
        return match;
    }

    public string ReadIdentifier(Func<Rune, bool> first, Func<Rune, bool> rest,
        char escapeMarker, Func<int, Rune> readEscape, Func<int, Exception> invalidEscape, out bool escaped)
    {
        int start = Offset;
        StringBuilder? decoded = null;
        while (Offset < Text.Length)
        {
            var accepts = Offset == start ? first : rest;
            if (Text[Offset] == escapeMarker)
            {
                int escape = Offset++;
                Rune rune = readEscape(escape);
                if (!accepts(rune)) throw invalidEscape(escape);
                decoded ??= new StringBuilder(Text[start..escape]);
                decoded.Append(rune.ToString());
            }
            else
            {
                if (!Rune.TryGetRuneAt(Text, Offset, out Rune rune) || !accepts(rune)) break;
                decoded?.Append(Text, Offset, rune.Utf16SequenceLength);
                Offset += rune.Utf16SequenceLength;
            }
        }
        escaped = decoded is not null;
        return decoded?.ToString() ?? Text[start..Offset];
    }

    public bool TryReadDigits(int radix, char separator, bool hasDigit, out bool invalidSeparator)
    {
        invalidSeparator = false;
        if (!hasDigit)
        {
            if (DigitValue(At(Offset)) >= radix) return false;
            Offset++;
        }
        while (DigitValue(At(Offset)) < radix || At(Offset) == separator)
        {
            if (At(Offset) == separator && DigitValue(At(Offset + 1)) >= radix)
            {
                invalidSeparator = true;
                return false;
            }
            Offset++;
        }
        return true;
    }

    public bool TryReadFixedDigits(int radix, int count, out int value)
    {
        int position = Offset;
        bool succeeded = TryReadFixedDigits(Text, ref position, radix, count, out value, consumeOnFailure: true);
        Offset = position;
        return succeeded;
    }

    /// <summary>Reads exactly the requested digits. A failed read can leave the cursor at the first invalid digit.</summary>
    public static bool TryReadFixedDigits(ReadOnlySpan<char> text, ref int offset, int radix, int count, out int value,
        bool consumeOnFailure = false)
    {
        value = 0;
        int position = offset;
        for (int index = 0; index < count; index++)
        {
            int digit = position < text.Length ? DigitValue(text[position]) : int.MaxValue;
            if (digit >= radix)
            {
                if (consumeOnFailure) offset = position;
                return false;
            }
            value = value * radix + digit;
            position++;
        }
        offset = position;
        return true;
    }

    public (string Value, bool AlternateEnding) ReadDelimitedText<TState>(DelimitedTextRule rule,
        TextEscape<TState> readEscape, ref TState state, Func<int, Exception> unterminated)
    {
        int start = Offset++;
        StringBuilder value = new();
        while (Offset < Text.Length)
        {
            int position = Offset;
            char current = Text[Offset++];
            if (current == rule.Delimiter) return (value.ToString(), false);
            if (rule.AlternateEnding is string ending && Text.AsSpan(position).StartsWith(ending, StringComparison.Ordinal))
            {
                Offset = position + ending.Length;
                return (value.ToString(), true);
            }
            if (rule.Forbidden?.Invoke(current) == true) throw unterminated(position);
            if (current == rule.EscapeMarker) readEscape(value, ref state, position);
            else if (current == '\r' && rule.NormalizeLineEndings)
            {
                if (At(Offset) == '\n') Offset++;
                value.Append('\n');
            }
            else value.Append(current);
        }
        throw unterminated(start);
    }

    public int ReadPatternEnd(char delimiter, char escapeMarker, char classStart, char classEnd,
        Func<char, bool> forbidden, Func<int, Exception> unterminated)
    {
        int start = Offset++;
        bool inClass = false;
        while (Offset < Text.Length)
        {
            char current = Text[Offset++];
            if (forbidden(current)) break;
            if (current == escapeMarker)
            {
                if (Offset == Text.Length || forbidden(Text[Offset])) break;
                Offset++;
            }
            else if (current == delimiter && !inClass) return Offset - 1;
            else if (current == classStart) inClass = true;
            else if (current == classEnd) inClass = false;
        }
        throw unterminated(start);
    }

    public static int DigitValue(char value) => value switch
    {
        >= '0' and <= '9' => value - '0',
        >= 'a' and <= 'f' => value - 'a' + 10,
        >= 'A' and <= 'F' => value - 'A' + 10,
        _ => int.MaxValue,
    };
}

public readonly record struct DelimitedTextRule(char Delimiter, char EscapeMarker, string? AlternateEnding = null,
    Func<char, bool>? Forbidden = null, bool NormalizeLineEndings = false);

public delegate void TextEscape<TState>(StringBuilder value, ref TState state, int position);

/// <summary>A lexical production selected by input and the current lexical goal.</summary>
public sealed record LexicalRule<TReader, TToken>(
    Func<TReader, int, bool> Applies, Func<TReader, TToken> Read)
    where TReader : LexicalReader;

/// <summary>A comment delimiter and its optional position constraint.</summary>
public sealed record CommentRule(string Start, string? End = null,
    bool OnlyAtStart = false, bool OnlyAtLineStart = false);

/// <summary>Runs ordered lexical productions and records whether preceding trivia contains a line break.</summary>
public sealed class Tokenizer<TReader, TToken>(
    IReadOnlyList<LexicalRule<TReader, TToken>> rules,
    Func<char, bool> whiteSpace, Func<char, bool> lineTerminator,
    IReadOnlyList<CommentRule> comments,
    Func<TReader, TToken> end, Func<TToken, TToken> afterLineBreak,
    Func<TReader, string, int, Exception> error)
    where TReader : LexicalReader
{
    public TToken Read(TReader reader, int lexicalGoal)
        => Read(reader, lexicalGoal, initialLineStart: true);

    /// <summary>Reads a token from a source or a fragment whose first line may continue an enclosing production.</summary>
    public TToken Read(TReader reader, int lexicalGoal, bool initialLineStart)
    {
        bool hasLineBreak = SkipTrivia(reader, initialLineStart);
        TToken token = reader.Offset == reader.Text.Length ? end(reader) : ReadToken(reader, lexicalGoal);
        return hasLineBreak ? afterLineBreak(token) : token;
    }

    private TToken ReadToken(TReader reader, int goal)
    {
        for (int index = 0; index < rules.Count; index++)
            if (rules[index].Applies(reader, goal)) return rules[index].Read(reader);
        throw error(reader, "Unexpected character", reader.Offset);
    }

    private bool SkipTrivia(TReader reader, bool initialLineStart)
    {
        bool hasLineBreak = false;
        bool atLineStart = initialLineStart && reader.Offset == 0;
        while (reader.Offset < reader.Text.Length)
        {
            char value = reader.Text[reader.Offset];
            if (lineTerminator(value))
            {
                reader.Offset++;
                hasLineBreak = atLineStart = true;
            }
            else if (whiteSpace(value)) reader.Offset++;
            else
            {
                CommentRule? comment = null;
                for (int index = 0; index < comments.Count; index++)
                {
                    CommentRule rule = comments[index];
                    if (rule.OnlyAtStart && reader.Offset != 0 || rule.OnlyAtLineStart && !atLineStart) continue;
                    if (!reader.Matches(rule.Start)) continue;
                    comment = rule;
                    break;
                }
                if (comment is null) break;
                int start = reader.Offset;
                reader.Offset += comment.Start.Length;
                if (comment.End is string delimiter)
                {
                    while (reader.Offset < reader.Text.Length && !reader.Matches(delimiter))
                    {
                        if (lineTerminator(reader.Text[reader.Offset])) hasLineBreak = atLineStart = true;
                        reader.Offset++;
                    }
                    if (reader.Offset == reader.Text.Length)
                        throw error(reader, "Unterminated block comment", start);
                    reader.Offset += delimiter.Length;
                }
                else
                {
                    while (reader.Offset < reader.Text.Length && !lineTerminator(reader.Text[reader.Offset]))
                        reader.Offset++;
                }
            }
        }
        return hasLineBreak;
    }
}

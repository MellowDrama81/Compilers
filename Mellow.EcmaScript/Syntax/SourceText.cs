using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

/// <summary>A zero-based UTF-16 offset and a one-based line and column in the original source.</summary>
public readonly record struct SourcePosition(int Offset, int Line, int Column);

/// <summary>A half-open range in the original ECMAScript source text.</summary>
public readonly record struct SourceSpan(SourcePosition Start, SourcePosition End, string? SourceName);

internal sealed class SourceText
{
    private readonly SourceMap map;

    public SourceText(string text, string? sourceName)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        SourceName = sourceName;
        map = new SourceMap(text, IsLineTerminator);
    }

    public string Text { get; }
    public string? SourceName { get; }

    public SourceSpan Span(int start, int end) => new SourceSpan(Position(start), Position(end), SourceName);

    private SourcePosition Position(int offset)
    {
        var (line, column) = map.PositionAt(offset);
        return new SourcePosition(offset, line, column);
    }

    internal static bool IsLineTerminator(char value) => value is '\n' or '\r' or '\u2028' or '\u2029';
}

/// <summary>An ECMAScript syntax error with its position in the source text.</summary>
public sealed class EcmaSyntaxException : Exception
{
    internal EcmaSyntaxException(string message, SourceSpan span)
        : base($"{message} ({span.SourceName ?? "source"}:{span.Start.Line}:{span.Start.Column})") => Span = span;

    public SourceSpan Span { get; }
}

namespace Mellow.Compilers;

/// <summary>Names a terminal supplied by an <see cref="ITokenSource"/>.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class TerminalAttribute(string name, int lexicalGoal = 0) : Attribute
{
    public string Name { get; } = name;
    public int LexicalGoal { get; } = lexicalGoal;
}

/// <summary>Changes the inherited grammar flags for one constructor parameter and its descendants.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class GrammarContextAttribute : Attribute
{
    public int Enable { get; set; }
    public int Disable { get; set; }
}

/// <summary>Recognizes tokens at source offsets in the lexical goal requested by the grammar.</summary>
public interface ITokenSource
{
    bool TryRead(int offset, int grammarContext, TerminalAttribute terminal, out TerminalMatch match);
    bool IsEnd(int offset);
}

/// <summary>
/// A terminal value and the next source offset. A virtual token may keep the same offset.
/// Set <see cref="OnlyAtOffendingToken"/> on a virtual token that may match only when no production accepts input at that offset.
/// </summary>
public readonly record struct TerminalMatch(object Value, int End, int Cost = 0, bool OnlyAtOffendingToken = false);

/// <summary>A constructed syntax value and the selected constructor arguments in grammar order.</summary>
public sealed record TokenParseNode(object Value, IReadOnlyList<TokenParseNode> Children)
{
    /// <summary>The start of the production before any leading trivia is consumed.</summary>
    public int Origin { get; init; }
}

/// <summary>Reports where a token grammar could no longer match its input.</summary>
public sealed class TokenParseException(int offset) : Exception($"Unexpected input at source offset {offset}")
{
    public int Offset { get; } = offset;
}

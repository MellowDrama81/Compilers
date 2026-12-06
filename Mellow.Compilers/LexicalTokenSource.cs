namespace Mellow.Compilers;

/// <summary>Adapts a lexical grammar to a constructor grammar, caching reads by source offset and goal.</summary>
public sealed class LexicalTokenSource<TToken, TError>(
    Func<int, int, TToken> scan, Func<TToken, bool> isEnd,
    LexicalTerminal<TToken, TError> match) : ITokenSource
    where TToken : struct
    where TError : Exception
{
    private readonly Dictionary<(int Offset, int Goal), TToken?> tokens = new();
    private readonly Dictionary<int, TError> errors = new();

    // A parser reads the same offset many times in a row, once for each terminal it tries there, alternating between
    // a few lexical goals. The last read of each small goal is kept so that most reads skip the dictionary.
    private const int RecentGoals = 4;
    private readonly int[] recentOffsets = [-1, -1, -1, -1];
    private readonly TToken?[] recentTokens = new TToken?[RecentGoals];

    public TToken? Read(int offset, int goal = 0)
    {
        bool recent = (uint)goal < RecentGoals;
        if (recent && recentOffsets[goal] == offset) return recentTokens[goal];
        if (!tokens.TryGetValue((offset, goal), out TToken? token))
        {
            try
            {
                token = scan(offset, goal);
            }
            catch (TError error)
            {
                ReportError(offset, error);
            }
            tokens.Add((offset, goal), token);
        }
        if (recent)
        {
            recentOffsets[goal] = offset;
            recentTokens[goal] = token;
        }
        return token;
    }

    public void ReportError(int offset, TError error) => errors.TryAdd(offset, error);

    public TError? ErrorAt(int offset) => errors.GetValueOrDefault(offset);

    public bool IsEnd(int offset) => Read(offset) is TToken token && isEnd(token);

    public bool TryRead(int offset, int grammarContext, TerminalAttribute terminal, out TerminalMatch result)
    {
        if (Read(offset, terminal.LexicalGoal) is TToken token)
            return match(this, token, offset, grammarContext, terminal, out result);
        result = default;
        return false;
    }
}

public delegate bool LexicalTerminal<TToken, TError>(LexicalTokenSource<TToken, TError> source, TToken token,
    int offset, int grammarContext, TerminalAttribute terminal, out TerminalMatch match)
    where TToken : struct
    where TError : Exception;

namespace Mellow.Compilers;

/// <summary>Maps UTF-16 offsets to one-based source coordinates.</summary>
public sealed class SourceMap
{
    private readonly int[] lineStarts;

    public SourceMap(string text, Func<char, bool> isLineTerminator, bool combineCrLf = true)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<int> starts = [0];
        for (int index = 0; index < text.Length; index++)
        {
            if (!isLineTerminator(text[index])) continue;
            if (combineCrLf && text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
            starts.Add(index + 1);
        }
        lineStarts = starts.ToArray();
    }

    public (int Line, int Column) PositionAt(int offset)
    {
        int index = Array.BinarySearch(lineStarts, offset);
        int lineIndex = index >= 0 ? index : ~index - 1;
        return (lineIndex + 1, offset - lineStarts[lineIndex] + 1);
    }
}

/// <summary>Computes node ranges from the consuming terminals of a token parse tree.</summary>
public sealed class TokenTreeRanges(TokenParseNode root, Func<object, (int Start, int End)?> terminalRange)
{
    private readonly Lazy<Dictionary<TokenParseNode, (int Start, int End)>> ranges =
        new(() => Collect(root, terminalRange));

    public bool TryGetRange(TokenParseNode node, out (int Start, int End) range) =>
        ranges.Value.TryGetValue(node, out range);

    private static Dictionary<TokenParseNode, (int Start, int End)> Collect(TokenParseNode root,
        Func<object, (int Start, int End)?> terminalRange)
    {
        Dictionary<TokenParseNode, (int Start, int End)> ranges = new(ReferenceEqualityComparer.Instance);
        Stack<(TokenParseNode Node, bool ChildrenVisited)> pending = new();
        pending.Push((root, false));
        while (pending.TryPop(out var work))
        {
            var node = work.Node;
            if (terminalRange(node.Value) is { } terminal)
            {
                ranges.Add(node, terminal);
            }
            else if (work.ChildrenVisited)
            {
                int start = node.Origin;
                int end = start;
                foreach (TokenParseNode child in node.Children)
                {
                    var range = ranges[child];
                    if (range.Start == range.End) continue;
                    if (start == end) start = range.Start;
                    end = range.End;
                }
                ranges.Add(node, (start, end));
            }
            else
            {
                pending.Push((node, true));
                for (int index = node.Children.Count - 1; index >= 0; index--)
                    pending.Push((node.Children[index], false));
            }
        }
        return ranges;
    }
}

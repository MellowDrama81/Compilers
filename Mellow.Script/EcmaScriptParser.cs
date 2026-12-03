using Mellow.Compilers;
using Mellow.Script.Syntax;

namespace Mellow.Script;

/// <summary>Parses ECMAScript 2026 source and reports syntax errors before evaluation.</summary>
public static class EcmaScriptParser
{
    public static EcmaSyntaxTree ParseScript(string source, string? sourceName = null)
    {
        EcmaSyntaxTree? result = null;
        ParseGoals.Script(source, sourceName, (text, root) => result = new EcmaSyntaxTree(text, root));
        return result!;
    }

    public static EcmaSyntaxTree ParseModule(string source, string? sourceName = null)
    {
        EcmaSyntaxTree? result = null;
        ParseGoals.Module(source, sourceName, (text, root) => result = new EcmaSyntaxTree(text, root));
        return result!;
    }

    public static EcmaSyntaxTree ParseEval(string source, bool strictCaller = false, string? sourceName = null)
    {
        EcmaSyntaxTree? result = null;
        ParseGoals.Eval(source, strictCaller, sourceName, (text, root) => result = new EcmaSyntaxTree(text, root));
        return result!;
    }

    public static (EcmaSyntaxTree Parameters, EcmaSyntaxTree Body) ParseDynamicFunction(string parameters, string body,
        FunctionFlavor flavor = FunctionFlavor.Ordinary, string? sourceName = null)
    {
        EcmaSyntaxTree? parameterTree = null;
        EcmaSyntaxTree? bodyTree = null;
        ParseGoals.DynamicFunction(parameters, body, flavor, sourceName,
            (text, root) => parameterTree = new EcmaSyntaxTree(text, root),
            (text, root) => bodyTree = new EcmaSyntaxTree(text, root));
        return (parameterTree!, bodyTree!);
    }
}

/// <summary>A constructor-defined syntax tree with locations in its original source.</summary>
public sealed class EcmaSyntaxTree
{
    private readonly SourceText source;
    private readonly Lazy<Dictionary<TokenParseNode, (int Start, int End)>> spans;

    internal EcmaSyntaxTree(SourceText source, TokenParseNode root)
    {
        this.source = source;
        Root = root;
        spans = new Lazy<Dictionary<TokenParseNode, (int Start, int End)>>(CollectSpans);
    }

    public TokenParseNode Root { get; }

    /// <summary>The span of the entire source, including leading and trailing trivia.</summary>
    public SourceSpan Span => source.Span(0, source.Text.Length);

    /// <summary>Finds the span of a node within this tree, excluding trivia before and after its tokens.</summary>
    public SourceSpan SpanOf(TokenParseNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (ReferenceEquals(node, Root)) return Span;
        if (!spans.Value.TryGetValue(node, out var range))
            throw new ArgumentException("The node belongs to a different syntax tree.", nameof(node));
        return source.Span(range.Start, range.End);
    }

    private Dictionary<TokenParseNode, (int Start, int End)> CollectSpans()
    {
        Dictionary<TokenParseNode, (int Start, int End)> ranges = new(ReferenceEqualityComparer.Instance);
        Stack<(TokenParseNode Node, bool ChildrenVisited)> pending = new();
        pending.Push((Root, false));
        while (pending.TryPop(out var work))
        {
            TokenParseNode node = work.Node;
            if (node.Value is Syntax.Token token)
            {
                ranges.Add(node, (token.Start, token.End));
            }
            else if (work.ChildrenVisited)
            {
                int start = node.Origin;
                int end = start;
                foreach (TokenParseNode child in node.Children)
                {
                    var childRange = ranges[child];
                    if (childRange.Start == childRange.End) continue;
                    if (start == end) start = childRange.Start;
                    end = childRange.End;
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

using Mellow.Compilers;
using Mellow.EcmaScript.Syntax;

namespace Mellow.EcmaScript;

/// <summary>Parses ECMAScript 2026 source and reports syntax errors before evaluation.</summary>
public static class EcmaScriptParser
{
    public static EcmaSyntaxTree ParseScript(string source, string? sourceName = null) =>
        Parser.Parse<ScriptRoot>(source, new ParseOptions(sourceName)).Tree;

    public static EcmaSyntaxTree ParseModule(string source, string? sourceName = null) =>
        Parser.Parse<ModuleRoot>(source, new ParseOptions(sourceName)).Tree;

    public static EcmaSyntaxTree ParseEval(string source, bool strictCaller = false, string? sourceName = null) =>
        Parser.Parse<EvalRoot>(source, new EvalParseOptions(strictCaller, sourceName)).Tree;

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
    private readonly TokenTreeRanges spans;

    internal EcmaSyntaxTree(SourceText source, TokenParseNode root)
    {
        this.source = source;
        Root = root;
        spans = new TokenTreeRanges(root, value => value is Syntax.Token token ? (token.Start, token.End) : null);
    }

    public TokenParseNode Root { get; }

    internal string Text => source.Text;

    /// <summary>The span of the entire source, including leading and trailing trivia.</summary>
    public SourceSpan Span => source.Span(0, source.Text.Length);

    /// <summary>Finds the span of a node within this tree, excluding trivia before and after its tokens.</summary>
    public SourceSpan SpanOf(TokenParseNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (ReferenceEquals(node, Root)) return Span;
        if (!spans.TryGetRange(node, out var range))
            throw new ArgumentException("The node belongs to a different syntax tree.", nameof(node));
        return source.Span(range.Start, range.End);
    }
}

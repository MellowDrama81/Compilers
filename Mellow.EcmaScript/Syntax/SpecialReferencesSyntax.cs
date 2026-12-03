using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal sealed class NewTargetSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public NewTargetSyntax([Terminal("new-target")] Token keyword, [Terminal(".")] Token dot,
        [Terminal("target")] Token target)
    {
        Start = keyword.Start;
        End = target.End;
    }

    public int Start { get; }
    public int End { get; }
}

internal sealed class ImportMetaSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public ImportMetaSyntax([Terminal("import-meta")] Token keyword, [Terminal(".")] Token dot,
        [Terminal("meta")] Token meta)
    {
        Start = keyword.Start;
        End = meta.End;
    }

    public int Start { get; }
    public int End { get; }
}

internal sealed class SuperPropertySyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public SuperPropertySyntax([Terminal("super-property")] Token keyword, [Terminal(".")] Token dot,
        [Terminal("Identifier")] Token name)
    {
        Start = keyword.Start;
        End = name.End;
        Name = name;
    }

    [Nonterminal]
    public SuperPropertySyntax([Terminal("super-property")] Token keyword, [Terminal("[")] Token open,
        IExpressionSyntax key, [Terminal("]")] Token close)
    {
        Start = keyword.Start;
        End = close.End;
        Key = key;
    }

    public int Start { get; }
    public int End { get; }
    public Token? Name { get; }
    public IExpressionSyntax? Key { get; }
}

internal sealed class SuperInvocationSyntax : ICallExpressionSyntax
{
    [Nonterminal]
    public SuperInvocationSyntax([Terminal("super-call")] Token keyword, CallArgumentsSyntax arguments)
    {
        Keyword = keyword;
        Arguments = arguments;
    }

    public Token Keyword { get; }
    public CallArgumentsSyntax Arguments { get; }
    public int Start => Keyword.Start;
    public int End => Arguments.End;
}

internal sealed class PrivateInSyntax : IRelationalSyntax
{
    [Nonterminal]
    public PrivateInSyntax([Terminal("PrivateIdentifier")] Token name, [Terminal("in")] Token operation, IShiftSyntax target)
    {
        Name = name;
        Operator = operation;
        Target = target;
    }

    public Token Name { get; }
    public Token Operator { get; }
    public IShiftSyntax Target { get; }
    public int Start => Name.Start;
    public int End => Target.End;
}

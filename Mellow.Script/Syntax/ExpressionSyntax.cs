using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal interface IExpressionSyntax
{
    int Start { get; }
    int End { get; }
}

internal interface ICallSyntax : IUpdateSyntax;
internal interface INewExpressionSyntax : ICallSyntax;
internal interface IChainReceiverSyntax : ICallSyntax;
internal interface IUnchainedReceiverSyntax : IChainReceiverSyntax;
internal interface IMemberExpressionSyntax : INewExpressionSyntax, IUnchainedReceiverSyntax;
internal interface ICallExpressionSyntax : IUnchainedReceiverSyntax;
internal interface IOptionalExpressionSyntax : IChainReceiverSyntax;

internal sealed class IdentifierSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public IdentifierSyntax([Terminal("identifier")] Token token) => Token = token;

    public Token Token { get; }
    public int Start => Token.Start;
    public int End => Token.End;
}

internal sealed class NumericLiteralSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public NumericLiteralSyntax([Terminal("Number")] Token token) => Token = token;

    public Token Token { get; }
    public int Start => Token.Start;
    public int End => Token.End;
}

internal sealed class LiteralSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public LiteralSyntax([Terminal("op-primitive")] Token token) => Token = token;

    public Token Token { get; }
    public int Start => Token.Start;
    public int End => Token.End;
}

internal sealed class RegexLiteralSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public RegexLiteralSyntax([Terminal("RegularExpression", (int)LexicalGoal.RegularExpression)] Token token) =>
        Token = token;

    public Token Token { get; }
    public int Start => Token.Start;
    public int End => Token.End;
}

internal sealed class ParenthesizedSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public ParenthesizedSyntax([Terminal("(")] Token open, IExpressionSyntax inner, [Terminal(")")] Token close)
    {
        Inner = inner;
        Start = open.Start;
        End = close.End;
    }

    public IExpressionSyntax Inner { get; }
    public int Start { get; }
    public int End { get; }
}

internal abstract class InvocationSyntax(ICallSyntax callee, CallArgumentsSyntax arguments, bool optional) : ICallSyntax
{
    public ICallSyntax Callee { get; } = callee;
    public CallArgumentsSyntax Arguments { get; } = arguments;
    public bool Optional { get; } = optional;
    public int Start => Callee.Start;
    public int End => Arguments.End;
}

internal sealed class DirectInvocationSyntax : InvocationSyntax, ICallExpressionSyntax
{
    [Nonterminal]
    public DirectInvocationSyntax(IUnchainedReceiverSyntax callee, CallArgumentsSyntax arguments)
        : base(callee, arguments, optional: false) { }
}

internal sealed class OptionalInvocationSyntax : InvocationSyntax, IOptionalExpressionSyntax
{
    [Nonterminal]
    public OptionalInvocationSyntax(IChainReceiverSyntax callee, [Terminal("?.")] Token optional,
        CallArgumentsSyntax arguments) : base(callee, arguments, optional: true) { }

    [Nonterminal]
    public OptionalInvocationSyntax(IOptionalExpressionSyntax callee, CallArgumentsSyntax arguments)
        : base(callee, arguments, optional: false) { }
}

internal abstract class NewSyntax(Token keyword, INewExpressionSyntax callee, CallArgumentsSyntax? arguments) : ICallSyntax
{
    public INewExpressionSyntax Callee { get; } = callee;
    public CallArgumentsSyntax? Arguments { get; } = arguments;
    public int Start => keyword.Start;
    public int End => Arguments?.End ?? Callee.End;
}

internal sealed class BareNewSyntax : NewSyntax, INewExpressionSyntax
{
    [Nonterminal]
    public BareNewSyntax([Terminal("new")] Token keyword, INewExpressionSyntax callee)
        : base(keyword, callee, null) { }
}

internal sealed class NewWithArgumentsSyntax : NewSyntax, IMemberExpressionSyntax
{
    [Nonterminal]
    public NewWithArgumentsSyntax([Terminal("new")] Token keyword, IMemberExpressionSyntax callee,
        CallArgumentsSyntax arguments) : base(keyword, callee, arguments) { }
}

internal sealed class ImportCallSyntax : ICallExpressionSyntax
{
    [Nonterminal]
    public ImportCallSyntax([Terminal("import")] Token keyword, [Terminal("(")] Token open,
        IAssignmentSyntax specifier, [Terminal(")")] Token close)
        : this(keyword, specifier, null, close) { }

    [Nonterminal]
    public ImportCallSyntax([Terminal("import")] Token keyword, [Terminal("(")] Token open,
        IAssignmentSyntax specifier, [Terminal(",")] Token comma, [Terminal(")")] Token close)
        : this(keyword, specifier, null, close) { }

    [Nonterminal]
    public ImportCallSyntax([Terminal("import")] Token keyword, [Terminal("(")] Token open,
        IAssignmentSyntax specifier, [Terminal(",")] Token comma, IAssignmentSyntax options,
        [Terminal(")")] Token close) : this(keyword, specifier, options, close) { }

    [Nonterminal]
    public ImportCallSyntax([Terminal("import")] Token keyword, [Terminal("(")] Token open,
        IAssignmentSyntax specifier, [Terminal(",")] Token comma, IAssignmentSyntax options,
        [Terminal(",")] Token trailing, [Terminal(")")] Token close) : this(keyword, specifier, options, close) { }

    private ImportCallSyntax(Token keyword, IAssignmentSyntax specifier, IAssignmentSyntax? options, Token close)
    {
        Start = keyword.Start;
        End = close.End;
        Specifier = specifier;
        Options = options;
    }

    public int Start { get; }
    public int End { get; }
    public IAssignmentSyntax Specifier { get; }
    public IAssignmentSyntax? Options { get; }
}

internal sealed class CallArgumentsSyntax
{
    [Nonterminal]
    public CallArgumentsSyntax([Terminal("(")] Token open, [Terminal(")")] Token close)
        : this(open, close, null) { }

    [Nonterminal]
    public CallArgumentsSyntax([Terminal("(")] Token open, ArgumentListSyntax arguments, [Terminal(")")] Token close)
        : this(open, close, arguments) { }

    [Nonterminal]
    public CallArgumentsSyntax([Terminal("(")] Token open, ArgumentListSyntax arguments, [Terminal(",")] Token comma,
        [Terminal(")")] Token close) : this(open, close, arguments) { }

    private CallArgumentsSyntax(Token open, Token close, ArgumentListSyntax? arguments)
    {
        Start = open.Start;
        End = close.End;
        Items = arguments;
    }

    public ArgumentListSyntax? Items { get; }
    public int Start { get; }
    public int End { get; }
}

internal sealed class ArgumentListSyntax
{
    [Nonterminal]
    public ArgumentListSyntax(ArgumentSyntax argument) => Last = argument;

    [Nonterminal]
    public ArgumentListSyntax(ArgumentListSyntax previous, [Terminal(",")] Token comma, ArgumentSyntax argument)
    {
        Previous = previous;
        Last = argument;
    }

    public ArgumentListSyntax? Previous { get; }
    public ArgumentSyntax Last { get; }
}

internal sealed class ArgumentSyntax
{
    [Nonterminal]
    public ArgumentSyntax(IAssignmentSyntax value) => Value = value;

    [Nonterminal]
    public ArgumentSyntax([Terminal("...")] Token spread, IAssignmentSyntax value)
    {
        Spread = spread;
        Value = value;
    }

    public Token? Spread { get; }
    public IAssignmentSyntax Value { get; }
}

internal sealed class TemplateSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public TemplateSyntax(TemplatePartsSyntax parts)
    {
        Parts = parts;
        foreach (Token part in parts.Tokens())
        {
            if ((part.Flags & TokenFlags.InvalidTemplateEscape) != 0)
                throw new EarlySyntaxError("Invalid escape sequence in untagged template", part.Start, part.End);
        }
    }

    public TemplatePartsSyntax Parts { get; }
    public int Start => Parts.Start;
    public int End => Parts.End;
}

internal sealed class TemplatePartsSyntax
{
    [Nonterminal]
    public TemplatePartsSyntax([Terminal("NoSubstitutionTemplate")] Token text) => Head = text;

    [Nonterminal]
    public TemplatePartsSyntax([Terminal("TemplateHead")] Token head, IExpressionSyntax substitution, TemplateRest rest)
    {
        Head = head;
        Substitution = substitution;
        Rest = rest;
    }

    public Token Head { get; }
    public IExpressionSyntax? Substitution { get; }
    public TemplateRest? Rest { get; }
    public int Start => Head.Start;
    public int End => Rest?.End ?? Head.End;

    public IEnumerable<Token> Tokens()
    {
        yield return Head;
        for (TemplateRest? rest = Rest; rest is not null; rest = rest.Rest) yield return rest.Part;
    }
}

internal abstract class TaggedTemplateSyntax(ICallSyntax tag, TemplatePartsSyntax template) : ICallSyntax
{
    public ICallSyntax Tag { get; } = tag;
    public TemplatePartsSyntax Template { get; } = template;
    public int Start => Tag.Start;
    public int End => Template.End;
}

internal sealed class MemberTaggedTemplateSyntax : TaggedTemplateSyntax, IMemberExpressionSyntax
{
    [Nonterminal]
    public MemberTaggedTemplateSyntax(IMemberExpressionSyntax tag, TemplatePartsSyntax template) : base(tag, template) { }
}

internal sealed class CallTaggedTemplateSyntax : TaggedTemplateSyntax, ICallExpressionSyntax
{
    [Nonterminal]
    public CallTaggedTemplateSyntax(ICallExpressionSyntax tag, TemplatePartsSyntax template) : base(tag, template) { }
}

internal sealed class OptionalTaggedTemplateSyntax : TaggedTemplateSyntax, IOptionalExpressionSyntax
{
    [Nonterminal]
    public OptionalTaggedTemplateSyntax(IOptionalExpressionSyntax tag, TemplatePartsSyntax template) : base(tag, template) =>
        throw new EarlySyntaxError("An optional chain cannot tag a template", template.Start, template.End);

    [Nonterminal]
    public OptionalTaggedTemplateSyntax(IChainReceiverSyntax tag, [Terminal("?.")] Token optional,
        TemplatePartsSyntax template) : base(tag, template) =>
        throw new EarlySyntaxError("An optional chain cannot tag a template", optional.Start, optional.End);
}

internal sealed class TemplateRest
{
    [Nonterminal]
    public TemplateRest([Terminal("TemplateTail", (int)LexicalGoal.TemplateTail)] Token tail) => Part = tail;

    [Nonterminal]
    public TemplateRest([Terminal("TemplateMiddle", (int)LexicalGoal.TemplateTail)] Token middle,
        IExpressionSyntax substitution, TemplateRest rest)
    {
        Part = middle;
        Substitution = substitution;
        Rest = rest;
    }

    public Token Part { get; }
    public IExpressionSyntax? Substitution { get; }
    public TemplateRest? Rest { get; }
    public int End => Rest?.End ?? Part.End;
}

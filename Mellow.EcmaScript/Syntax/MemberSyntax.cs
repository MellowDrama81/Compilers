using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal abstract class MemberSyntax : ICallSyntax
{
    protected MemberSyntax(ICallSyntax target, MemberPartSyntax suffix, bool optional)
    {
        Target = target;
        Name = suffix.Name;
        Key = suffix.Key;
        End = suffix.End;
        Optional = optional;
    }

    public ICallSyntax Target { get; }
    public Token? Name { get; }
    public IExpressionSyntax? Key { get; }
    public bool Optional { get; }
    public int Start => Target.Start;
    public int End { get; }
}

internal sealed class MemberAccessSyntax : MemberSyntax, IMemberExpressionSyntax
{
    [Nonterminal]
    public MemberAccessSyntax(IMemberExpressionSyntax target, MemberSuffixSyntax suffix)
        : base(target, suffix, optional: false) { }
}

internal sealed class CallMemberAccessSyntax : MemberSyntax, ICallExpressionSyntax
{
    [Nonterminal]
    public CallMemberAccessSyntax(ICallExpressionSyntax target, MemberSuffixSyntax suffix)
        : base(target, suffix, optional: false) { }
}

internal sealed class OptionalMemberAccessSyntax : MemberSyntax, IOptionalExpressionSyntax
{
    [Nonterminal]
    public OptionalMemberAccessSyntax(IChainReceiverSyntax target, OptionalMemberSuffixSyntax suffix)
        : base(target, suffix, optional: true) { }

    [Nonterminal]
    public OptionalMemberAccessSyntax(IOptionalExpressionSyntax target, MemberSuffixSyntax suffix)
        : base(target, suffix, optional: false) { }
}

internal abstract class MemberPartSyntax
{
    protected MemberPartSyntax(Token name)
    {
        Name = name;
        End = name.End;
    }

    protected MemberPartSyntax(IExpressionSyntax key, Token close)
    {
        Key = key;
        End = close.End;
    }

    public Token? Name { get; }
    public IExpressionSyntax? Key { get; }
    public int End { get; }
}

internal sealed class MemberSuffixSyntax : MemberPartSyntax
{
    [Nonterminal]
    public MemberSuffixSyntax([Terminal(".")] Token dot, [Terminal("member-name")] Token name) : base(name) { }

    [Nonterminal]
    public MemberSuffixSyntax([Terminal("[")] Token open, IExpressionSyntax key, [Terminal("]")] Token close)
        : base(key, close) { }
}

internal sealed class OptionalMemberSuffixSyntax : MemberPartSyntax
{
    [Nonterminal]
    public OptionalMemberSuffixSyntax([Terminal("?.")] Token optional, [Terminal("member-name")] Token name)
        : base(name) { }

    [Nonterminal]
    public OptionalMemberSuffixSyntax([Terminal("?.")] Token optional, [Terminal("[")] Token open,
        IExpressionSyntax key, [Terminal("]")] Token close) : base(key, close) { }
}

internal static class AssignmentTarget
{
    public static void RequireAssignment(IExpressionSyntax syntax, bool allowCall = false, bool strict = false)
    {
        switch (syntax)
        {
            case ArraySyntax array:
                for (int index = 0; index < array.Elements.Count; index++)
                {
                    if (array.Elements[index].Argument is not ArgumentSyntax argument) continue;
                    if (argument.Spread is Token rest)
                    {
                        RequireLast(rest, index, array.Elements.Count, array.TrailingComma);
                        RequireAssignment(argument.Value, strict: strict);
                    }
                    else RequireElement(argument.Value, strict);
                }
                break;
            case ObjectSyntax obj:
                for (int index = 0; index < obj.Properties.Count; index++)
                {
                    ObjectPropertySyntax property = obj.Properties[index];
                    if (property.Method is ObjectMethodSyntax method)
                        throw new EarlySyntaxError("A destructuring assignment cannot contain a method", method.Start, method.End);
                    if (property.Spread is Token rest)
                    {
                        RequireLast(rest, index, obj.Properties.Count, obj.TrailingComma);
                        RequireSimple(property.Value!, strict: strict);
                    }
                    else if (property.InitializedName is IdentifierSyntax identifier)
                        RequireSimple(identifier, strict: strict);
                    else RequireElement(property.Value!, strict);
                }
                break;
            default:
                RequireSimple(syntax, allowCall, strict);
                break;
        }
    }

    private static void RequireElement(IAssignmentSyntax expression, bool strict) =>
        RequireAssignment(expression is AssignmentSyntax { Operator.Value: "=" } assignment ? assignment.Left : expression,
            strict: strict);

    private static void RequireLast(Token rest, int index, int count, bool trailingComma)
    {
        if (index + 1 != count || trailingComma)
            throw new EarlySyntaxError("Rest element must end the assignment pattern", rest.Start, rest.End);
    }

    public static void RequireSimple(IExpressionSyntax syntax, bool allowCall = false, bool strict = false)
    {
        while (syntax is ParenthesizedSyntax wrapper) syntax = wrapper.Inner;
        if (syntax is IdentifierSyntax identifier)
        {
            Token name = identifier.Token;
            if ((strict || (name.Flags & TokenFlags.StrictContext) != 0) && name.Value is "eval" or "arguments")
                throw new EarlySyntaxError("Invalid assignment target in strict mode", name.Start, name.End);
            return;
        }
        if (syntax is SuperPropertySyntax || syntax is MemberSyntax member && !ContainsOptionalChain(member)) return;
        if (allowCall && !strict && syntax is DirectInvocationSyntax) return;
        throw new EarlySyntaxError("Invalid assignment target", syntax.Start, syntax.End);
    }

    private static bool ContainsOptionalChain(ICallSyntax syntax)
    {
        while (true)
        {
            switch (syntax)
            {
                case MemberSyntax { Optional: false } member:
                    syntax = member.Target;
                    break;
                case InvocationSyntax { Optional: false } call:
                    syntax = call.Callee;
                    break;
                default:
                    return syntax is MemberSyntax { Optional: true } or InvocationSyntax { Optional: true };
            }
        }
    }
}

internal sealed class EarlySyntaxError(string message, int start, int end) : Exception(message)
{
    public int Start { get; } = start;
    public int End { get; } = end;
}

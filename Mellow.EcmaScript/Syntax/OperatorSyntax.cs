using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal interface IAssignmentSyntax : IExpressionSyntax;
internal interface IConditionalSyntax : IAssignmentSyntax;
internal interface IShortCircuitSyntax : IConditionalSyntax;
internal interface ILogicalOrSyntax : IShortCircuitSyntax;
internal interface ICoalesceSyntax : IShortCircuitSyntax;
internal interface ILogicalAndSyntax : ILogicalOrSyntax;
internal interface IBitwiseOrSyntax : ILogicalAndSyntax;
internal interface IBitwiseXorSyntax : IBitwiseOrSyntax;
internal interface IBitwiseAndSyntax : IBitwiseXorSyntax;
internal interface IEqualitySyntax : IBitwiseAndSyntax;
internal interface IRelationalSyntax : IEqualitySyntax;
internal interface IShiftSyntax : IRelationalSyntax;
internal interface IAdditiveSyntax : IShiftSyntax;
internal interface IMultiplicativeSyntax : IAdditiveSyntax;
internal interface IPowerSyntax : IMultiplicativeSyntax;
internal interface IUnarySyntax : IPowerSyntax;
internal interface IUpdateSyntax : IUnarySyntax;

internal abstract class BinarySyntax(IExpressionSyntax left, Token operation, IExpressionSyntax right)
{
    public IExpressionSyntax Left { get; } = left;
    public Token Operator { get; } = operation;
    public IExpressionSyntax Right { get; } = right;
    public int Start => Left.Start;
    public int End => Right.End;
}

internal sealed class SequenceSyntax : BinarySyntax, IExpressionSyntax
{
    [Nonterminal]
    public SequenceSyntax(IExpressionSyntax left, [Terminal(",")] Token operation, IAssignmentSyntax right)
        : base(left, operation, right) { }
}

internal sealed class LogicalOrSyntax : BinarySyntax, ILogicalOrSyntax
{
    [Nonterminal]
    public LogicalOrSyntax(ILogicalOrSyntax left, [Terminal("||")] Token operation, ILogicalAndSyntax right)
        : base(left, operation, right) { }
}

internal sealed class LogicalAndSyntax : BinarySyntax, ILogicalAndSyntax
{
    [Nonterminal]
    public LogicalAndSyntax(ILogicalAndSyntax left, [Terminal("&&")] Token operation, IBitwiseOrSyntax right)
        : base(left, operation, right) { }
}

internal sealed class CoalesceSyntax : BinarySyntax, ICoalesceSyntax
{
    [Nonterminal]
    public CoalesceSyntax(IBitwiseOrSyntax left, [Terminal("??")] Token operation, IBitwiseOrSyntax right)
        : base(left, operation, right) { }

    [Nonterminal]
    public CoalesceSyntax(ICoalesceSyntax left, [Terminal("??")] Token operation, IBitwiseOrSyntax right)
        : base(left, operation, right) { }
}

internal sealed class BitwiseOrSyntax : BinarySyntax, IBitwiseOrSyntax
{
    [Nonterminal]
    public BitwiseOrSyntax(IBitwiseOrSyntax left, [Terminal("|")] Token operation, IBitwiseXorSyntax right)
        : base(left, operation, right) { }
}

internal sealed class BitwiseXorSyntax : BinarySyntax, IBitwiseXorSyntax
{
    [Nonterminal]
    public BitwiseXorSyntax(IBitwiseXorSyntax left, [Terminal("^")] Token operation, IBitwiseAndSyntax right)
        : base(left, operation, right) { }
}

internal sealed class BitwiseAndSyntax : BinarySyntax, IBitwiseAndSyntax
{
    [Nonterminal]
    public BitwiseAndSyntax(IBitwiseAndSyntax left, [Terminal("&")] Token operation, IEqualitySyntax right)
        : base(left, operation, right) { }
}

internal sealed class EqualitySyntax : BinarySyntax, IEqualitySyntax
{
    [Nonterminal]
    public EqualitySyntax(IEqualitySyntax left, [Terminal("op-equality")] Token operation, IRelationalSyntax right)
        : base(left, operation, right) { }
}

internal sealed class RelationalSyntax : BinarySyntax, IRelationalSyntax
{
    [Nonterminal]
    public RelationalSyntax(IRelationalSyntax left, [Terminal("op-relational")] Token operation, IShiftSyntax right)
        : base(left, operation, right) { }
}

internal sealed class ShiftSyntax : BinarySyntax, IShiftSyntax
{
    [Nonterminal]
    public ShiftSyntax(IShiftSyntax left, [Terminal("op-shift")] Token operation, IAdditiveSyntax right)
        : base(left, operation, right) { }
}

internal sealed class AdditiveSyntax : BinarySyntax, IAdditiveSyntax
{
    [Nonterminal]
    public AdditiveSyntax(IAdditiveSyntax left, [Terminal("op-additive")] Token operation, IMultiplicativeSyntax right)
        : base(left, operation, right) { }
}

internal sealed class MultiplicativeSyntax : BinarySyntax, IMultiplicativeSyntax
{
    [Nonterminal]
    public MultiplicativeSyntax(IMultiplicativeSyntax left, [Terminal("op-multiplicative")] Token operation, IPowerSyntax right)
        : base(left, operation, right) { }
}

internal sealed class PowerSyntax : BinarySyntax, IPowerSyntax
{
    [Nonterminal]
    public PowerSyntax(IUpdateSyntax left, [Terminal("**")] Token operation, IPowerSyntax right)
        : base(left, operation, right) { }
}

internal sealed class ConditionalSyntax : IConditionalSyntax
{
    [Nonterminal]
    public ConditionalSyntax(IShortCircuitSyntax condition, [Terminal("?")] Token question,
        IAssignmentSyntax consequent, [Terminal(":")] Token colon, IAssignmentSyntax alternate)
    {
        Condition = condition;
        Consequent = consequent;
        Alternate = alternate;
    }

    public IShortCircuitSyntax Condition { get; }
    public IAssignmentSyntax Consequent { get; }
    public IAssignmentSyntax Alternate { get; }
    public int Start => Condition.Start;
    public int End => Alternate.End;
}

internal sealed class AssignmentSyntax : BinarySyntax, IAssignmentSyntax
{
    [Nonterminal]
    public AssignmentSyntax(ICallSyntax target, [Terminal("op-assignment")] Token operation, IAssignmentSyntax right)
        : base(target, operation, right)
    {
        bool allowCall = (operation.Flags & TokenFlags.AnnexB) != 0 && operation.Value is not ("&&=" or "||=" or "??=");
        if (operation.Value == "=") AssignmentTarget.RequireAssignment(target, allowCall);
        else AssignmentTarget.RequireSimple(target, allowCall);
    }
}

internal sealed class UnarySyntax : IUnarySyntax
{
    [Nonterminal]
    public UnarySyntax([Terminal("op-unary")] Token operation, IUnarySyntax argument)
    {
        Operator = operation;
        Argument = argument;
    }

    public Token Operator { get; }
    public IUnarySyntax Argument { get; }
    public int Start => Operator.Start;
    public int End => Argument.End;
}

internal sealed class UpdateSyntax : IUpdateSyntax
{
    [Nonterminal]
    public UpdateSyntax([Terminal("op-update")] Token operation, IUnarySyntax argument)
        : this(operation, argument, prefix: true) { }

    [Nonterminal]
    public UpdateSyntax(ICallSyntax argument, [Terminal("no-line-break")] Token sameLine,
        [Terminal("op-update")] Token operation) : this(operation, argument, prefix: false) { }

    private UpdateSyntax(Token operation, IUnarySyntax argument, bool prefix)
    {
        AssignmentTarget.RequireSimple(argument, allowCall: (operation.Flags & TokenFlags.AnnexB) != 0);
        Operator = operation;
        Argument = argument;
        Prefix = prefix;
    }

    public Token Operator { get; }
    public IUnarySyntax Argument { get; }
    public bool Prefix { get; }
    public int Start => Prefix ? Operator.Start : Argument.Start;
    public int End => Prefix ? Argument.End : Operator.End;
}

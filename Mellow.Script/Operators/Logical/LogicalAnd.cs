using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalAnd : BinaryOperation, ILogicalIntersection
    {
        [Nonterminal]
        public LogicalAnd(ILogicalIntersection left, [Literal("&&")] Token op, IBitwiseUnion right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.LogicalAnd(left, right);

        // Short-circuit: the right side is only evaluated when the left is truthy.
        public override IValue Resolve(Context context)
        {
            IValue left = Left.Resolve(context);
            if (!left.AsBool()) return BooleanValue.False;
            return BooleanValue.From(Right.Resolve(context).AsBool());
        }
    }
}

using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalOr : BinaryOperation, ILogicalUnion
    {
        [Nonterminal]
        public LogicalOr(ILogicalUnion left, [Literal("||")] Token op, ILogicalIntersection right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.LogicalOr(left, right);

        // Short-circuit: the right side is only evaluated when the left is falsy.
        public override IValue Resolve(Context context)
        {
            IValue left = Left.Resolve(context);
            if (left.AsBool()) return BooleanValue.True;
            return BooleanValue.From(Right.Resolve(context).AsBool());
        }
    }
}

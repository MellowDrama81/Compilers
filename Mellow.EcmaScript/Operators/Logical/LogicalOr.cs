using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Logical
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
            if (left.AsBool()) return left;
            return Apply(left, Right.Resolve(context));
        }
    }
}

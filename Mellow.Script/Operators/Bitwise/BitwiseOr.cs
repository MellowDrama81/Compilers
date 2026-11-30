using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseOr : BinaryOperation, IBitwiseUnion
    {
        [Nonterminal]
        public BitwiseOr(IBitwiseUnion left, [Literal("|")] Token op, IBitwiseDifference right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseOr(left, right);
    }
}

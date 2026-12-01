using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Subtraction : BinaryOperation, ISum
    {
        [Nonterminal]
        public Subtraction(ISum left, [Literal("-", NotFollowedBy = "-")] Token op, IProduct right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Subtract(left, right);
    }
}

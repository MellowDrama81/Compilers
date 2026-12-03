using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Arithmetic
{
    public class Subtraction : BinaryOperation, ISum
    {
        [Nonterminal]
        public Subtraction(ISum left, [Literal("-", NotFollowedBy = "-")] Token op, IProduct right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Subtract(left, right);
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Bitwise
{
    public class BitwiseOr : BinaryOperation, IBitwiseUnion
    {
        [Nonterminal]
        public BitwiseOr(IBitwiseUnion left, [Literal("|")] Token op, IBitwiseDifference right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseOr(left, right);
    }
}

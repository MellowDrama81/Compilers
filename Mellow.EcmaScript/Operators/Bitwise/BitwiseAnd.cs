using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Bitwise
{
    public class BitwiseAnd : BinaryOperation, IBitwiseIntersection
    {
        [Nonterminal]
        public BitwiseAnd(IBitwiseIntersection left, [Literal("&")] Token op, IEquality right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseAnd(left, right);
    }
}

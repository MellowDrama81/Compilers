using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseAnd : BinaryOperation, IBitwiseIntersection
    {
        [Nonterminal]
        public BitwiseAnd(IBitwiseIntersection left, [Literal("&")] Token op, IEquality right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseAnd(left, right);
    }
}

using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseXor : BinaryOperation, IBitwiseDifference
    {
        [Nonterminal]
        public BitwiseXor(IBitwiseDifference left, [Literal("^")] Token op, IBitwiseIntersection right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseXor(left, right);
    }
}

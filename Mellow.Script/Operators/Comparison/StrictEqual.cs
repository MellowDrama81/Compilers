using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Comparison
{
    public class StrictEqual : BinaryOperation, IEquality
    {
        [Nonterminal]
        public StrictEqual(IEquality left, [Literal("===")] Token op, IRelational right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.StrictEqual(left, right);
    }
}

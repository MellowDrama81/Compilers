using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Bitwise
{
    public class ShiftRight : BinaryOperation, IShift
    {
        [Nonterminal]
        public ShiftRight(IShift left, [Literal(">>")] Token op, ISum right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.ShiftRight(left, right);
    }
}

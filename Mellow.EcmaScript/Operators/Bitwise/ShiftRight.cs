using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Bitwise
{
    public class ShiftRight : BinaryOperation, IShift
    {
        [Nonterminal]
        public ShiftRight(IShift left, [Literal(">>")] Token op, ISum right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.ShiftRight(left, right);
    }
}

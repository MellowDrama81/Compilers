using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Comparison
{
    public class GreaterThanOrEqual : BinaryOperation, IRelational
    {
        [Nonterminal]
        public GreaterThanOrEqual(IRelational left, [Literal(">=")] Token op, IShift right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.GreaterThanOrEqual(left, right);
    }
}

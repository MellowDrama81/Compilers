using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Comparison
{
    public class GreaterThanOrEqual : BinaryOperation, IRelational
    {
        [Nonterminal]
        public GreaterThanOrEqual(IRelational left, [Literal(">=")] Token op, IShift right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.GreaterThanOrEqual(left, right);
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Arithmetic
{
    public class Negative : UnaryOperation, IUnary
    {
        [Nonterminal]
        public Negative([Literal("-", NotFollowedBy = "-")] Token op, IUnary child) : base(op, child) { }

        public override IValue Apply(IValue child) => Operations.Negative(child);
    }
}

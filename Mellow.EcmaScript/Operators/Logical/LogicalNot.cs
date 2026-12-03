using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Logical
{
    public class LogicalNot : UnaryOperation, IUnary
    {
        [Nonterminal]
        public LogicalNot([Literal("!")] Token op, IUnary child) : base(op, child) { }

        public override IValue Apply(IValue child) => Operations.LogicalNot(child);
    }
}

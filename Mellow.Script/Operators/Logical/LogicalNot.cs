using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalNot : UnaryOperation, IUnary
    {
        [Nonterminal]
        public LogicalNot([Literal("!")] Token op, IUnary child) : base(op, child) { }

        public override IValue Apply(IValue child) => Operations.LogicalNot(child);
    }
}

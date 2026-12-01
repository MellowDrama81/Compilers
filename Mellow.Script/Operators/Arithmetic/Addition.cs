using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Addition : BinaryOperation, ISum
    {
        [Nonterminal]
        public Addition(ISum left, [Literal("+", NotFollowedBy = "+")] Token op, IProduct right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Add(left, right);
    }
}

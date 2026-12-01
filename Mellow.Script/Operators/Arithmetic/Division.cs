using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Division : BinaryOperation, IProduct
    {
        [Nonterminal]
        public Division(IProduct left, [Literal("/")] Token op, IExponent right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Divide(left, right);
    }
}

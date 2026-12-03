using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Arithmetic
{
    public class Division : BinaryOperation, IProduct
    {
        [Nonterminal]
        public Division(IProduct left, [Literal("/")] Token op, IExponent right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Divide(left, right);
    }
}

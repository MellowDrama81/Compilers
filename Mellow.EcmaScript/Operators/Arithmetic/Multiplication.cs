using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Arithmetic
{
    public class Multiplication : BinaryOperation, IProduct
    {
        [Nonterminal]
        public Multiplication(IProduct left, [Literal("*")] Token op, IExponent right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Multiply(left, right);
    }
}

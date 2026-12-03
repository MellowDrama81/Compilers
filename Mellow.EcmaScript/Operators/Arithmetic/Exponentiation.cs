using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;
namespace Mellow.EcmaScript.Operators.Arithmetic
{
    /// <summary>
    /// <c>a ** b</c>. Right-associative, so <c>2 ** 3 ** 2</c> is <c>2 ** 9</c>. As in JavaScript, its left operand can't
    /// be a unary expression, so <c>-2 ** 2</c> is a syntax error; write <c>(-2) ** 2</c> or <c>-(2 ** 2)</c>.
    /// </summary>
    public class Exponentiation : BinaryOperation, IExponent
    {
        [Nonterminal]
        public Exponentiation(IUpdate left, [Literal("**")] Token op, IExponent right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Power(left, right);
    }
}
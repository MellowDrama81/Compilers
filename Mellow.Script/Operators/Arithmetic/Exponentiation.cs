using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;
namespace Mellow.Script.Operators.Arithmetic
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
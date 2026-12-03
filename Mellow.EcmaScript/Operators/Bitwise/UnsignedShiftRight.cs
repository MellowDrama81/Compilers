using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;
namespace Mellow.EcmaScript.Operators.Bitwise
{
    /// <summary><c>a >>> b</c>: an unsigned shift on 32 bits, as in JavaScript (see <see cref="Operations.UnsignedShiftRight"/>).</summary>
    public class UnsignedShiftRight : BinaryOperation, IShift
    {
        [Nonterminal]
        public UnsignedShiftRight(IShift left, [Literal(">>>")] Token op, ISum right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.UnsignedShiftRight(left, right);
    }
}
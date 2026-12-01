using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;
namespace Mellow.Script.Operators.Bitwise
{
    /// <summary><c>a >>> b</c>: an unsigned shift on 32 bits, as in JavaScript (see <see cref="Operations.UnsignedShiftRight"/>).</summary>
    public class UnsignedShiftRight : BinaryOperation, IShift
    {
        [Nonterminal]
        public UnsignedShiftRight(IShift left, [Literal(">>>")] Token op, ISum right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.UnsignedShiftRight(left, right);
    }
}
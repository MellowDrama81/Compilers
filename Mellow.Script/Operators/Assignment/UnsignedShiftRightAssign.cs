using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Operators.Comparison;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;
namespace Mellow.Script.Operators.Assignment
{
    public class UnsignedShiftRightAssign : OperationAssign
    {
        [Nonterminal]
        public UnsignedShiftRightAssign(IAssignableResolvable left, [Literal(">>>=")] Token op, IResolvable right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.UnsignedShiftRight(left, right);
    }
}
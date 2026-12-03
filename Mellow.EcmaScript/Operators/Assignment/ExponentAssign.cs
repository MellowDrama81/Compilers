using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;
namespace Mellow.EcmaScript.Operators.Assignment
{
    public class ExponentAssign : OperationAssign
    {
        [Nonterminal]
        public ExponentAssign(IAssignableResolvable left, [Literal("**=")] Token op, IResolvable right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Power(left, right);
    }
}
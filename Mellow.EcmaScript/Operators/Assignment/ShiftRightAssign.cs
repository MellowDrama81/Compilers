using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Operators.Assignment
{
    public class ShiftRightAssign : OperationAssign
    {
        [Nonterminal]
        public ShiftRightAssign(IAssignableResolvable left, [Literal(">>=")] Token op, IResolvable right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.ShiftRight(left, right);
    }
}

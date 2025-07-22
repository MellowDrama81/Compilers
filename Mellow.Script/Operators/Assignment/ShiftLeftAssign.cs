using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Assignment
{
    public class ShiftLeftAssign : OperationAssign
    {
        [Nonterminal]
        public ShiftLeftAssign(IAssignableResolvable left, [Literal("<<=")] string op, IResolvable right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.ShiftLeft(left, right);
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Operators.Assignment
{
    public class DivideAssign : OperationAssign
    {
        [Nonterminal]
        public DivideAssign(IAssignableResolvable left, [Literal("/=")] Token op, IResolvable right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Divide(left, right);
    }
}

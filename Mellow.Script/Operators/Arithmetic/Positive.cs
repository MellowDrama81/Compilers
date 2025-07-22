using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Positive : UnaryOperation
    {
        [Nonterminal]
        public Positive([Literal("+")] string op, IResolvable child) : base(op, child)
        {
        }

        public override IValue Apply(IValue child)
        {
            throw new NotImplementedException();
        }
    }
}

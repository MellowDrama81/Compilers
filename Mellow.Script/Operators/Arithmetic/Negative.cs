using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Negative : UnaryOperation
    {
        [Nonterminal]
        public Negative([Literal("-")] string op, IFactor child) : base(op, child)
        {
        }

        public override IValue Apply(IValue child) => Operations.Negative(child);
    }
}

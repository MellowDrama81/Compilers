using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalNot : UnaryOperation
    {
        [Nonterminal]
        public LogicalNot([Literal("!")] string op, IFactor child) : base(op, child) { }

        public override IValue Apply(IValue child) => Operations.LogicalNot(child);
    }
}

using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalAnd : BinaryOperation, ILogicalIntersection
    {
        [Nonterminal]
        public LogicalAnd(ILogicalIntersection left, [Literal("&&")] Token op, ILogicalUnion right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.LogicalAnd(left, right);
    }
}

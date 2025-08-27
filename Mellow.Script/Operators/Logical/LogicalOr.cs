using Mellow.Compilers;
using Mellow.Script.Operators.Bitwise;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalOr : BinaryOperation, ILogicalUnion
    {
        [Nonterminal]
        public LogicalOr(ILogicalUnion left, [Literal("||")] Token op, IBitwiseIntersection right) : base(left, op, right) { }
        public override IValue Apply(IValue left, IValue right) => Operations.LogicalOr(left, right);
    }
}

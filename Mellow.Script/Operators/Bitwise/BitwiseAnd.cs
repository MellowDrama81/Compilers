using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseAnd : BinaryOperation, IBitwiseIntersection
    {
        [Nonterminal]
        public BitwiseAnd(IBitwiseIntersection left, [Literal("&")] Token op, IBitwiseUnion right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseAnd(left, right);
    }
}

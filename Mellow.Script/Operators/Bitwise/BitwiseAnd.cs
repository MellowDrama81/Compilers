using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseAnd : BinaryOperation
    {
        [Nonterminal]
        public BitwiseAnd(BitwiseIntersection left, [Literal("&")] string op, BitwiseUnion right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseAnd(left, right);
    }
}

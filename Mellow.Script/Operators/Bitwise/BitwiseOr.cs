using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseOr : BinaryOperation
    {
        [Nonterminal]
        public BitwiseOr(BitwiseUnion left, [Literal("|")] string op, BitwiseDifference right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseOr(left, right);
    }
}

using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseXor : BinaryOperation
    {
        [Nonterminal]
        public BitwiseXor(IBitwiseDifference left, [Literal("^")] Token op, ISum right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.BitwiseXor(left, right);
    }
}

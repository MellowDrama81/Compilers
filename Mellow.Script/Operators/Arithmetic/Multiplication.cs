using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Multiplication : BinaryOperation, IProduct
    {
        [Nonterminal]
        public Multiplication(IProduct left, [Literal("*")] Token op, IFactor right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Multiply(left, right);
    }
}

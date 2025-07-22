using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Subtraction : BinaryOperation
    {
        [Nonterminal]
        public Subtraction(Sum left, [Literal("-")] string op, Product right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Subtract(left, right);
    }
}

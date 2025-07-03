using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Addition : BinaryOperation
    {
        [Nonterminal]
        public Addition(Sum left, [Terminal("+")] Token op, Product right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.Add(left, right);

    }
}

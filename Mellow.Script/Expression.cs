using Mellow.Compilers;
using Mellow.Script.Operators;
using Mellow.Script.Operators.Logical;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Expression : TransparentResolvable
    {
        [Nonterminal]
        public Expression(LogicalIntersection child) : base(child) { }

        [Nonterminal]
        public Expression(TernaryOperation child) : base(child) { }
    }
}

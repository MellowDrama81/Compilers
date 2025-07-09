using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalIntersection : TransparentResolvable
    {
        [Nonterminal]
        public LogicalIntersection(LogicalAnd child) : base(child) { }

        [Nonterminal]
        public LogicalIntersection(LogicalUnion child) : base(child) { }
    }
}

using Mellow.Compilers;
using Mellow.Script.Operators.Bitwise;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Logical
{
    public class LogicalUnion : TransparentResolvable
    {
        [Nonterminal]
        public LogicalUnion(LogicalOr child) : base(child) { }

        [Nonterminal]
        public LogicalUnion(BitwiseIntersection child) : base(child) { }
    }
}

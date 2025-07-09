using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseIntersection : TransparentResolvable
    {
        [Nonterminal]
        public BitwiseIntersection(BitwiseAnd child) : base(child) { }

        [Nonterminal]
        public BitwiseIntersection(BitwiseUnion child) : base(child) { }
    }
}

using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseUnion : TransparentResolvable
    {
        [Nonterminal]
        public BitwiseUnion(BitwiseOr child) : base(child) { }

        [Nonterminal]
        public BitwiseUnion(BitwiseDifference child) : base(child) { }
    }
}

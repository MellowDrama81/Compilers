using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Bitwise
{
    public class BitwiseDifference : TransparentResolvable
    {
        [Nonterminal]
        public BitwiseDifference(BitwiseXor child) : base(child) { }

        [Nonterminal]
        public BitwiseDifference(Sum child) : base(child) { }
    }
}

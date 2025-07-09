using Mellow.Compilers;
using Mellow.Script.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Factor : TransparentResolvable
    {
        [Nonterminal]
        public Factor(Constant child) : base(child)
        {
        }

        [Nonterminal]
        public Factor(Brackets child) : base(child)
        {
        }
    }
}

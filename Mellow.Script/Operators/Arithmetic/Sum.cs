using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Arithmetic
{
    [Ignore(typeof(WhitespacePattern))]
    public class Sum : TransparentResolvable
    {

        [Nonterminal]
        public Sum(Addition child) : base(child) { }

        [Nonterminal]
        public Sum(Subtraction child) : base(child) { }

        [Nonterminal]
        public Sum(Product child) : base(child) { }

    }
}

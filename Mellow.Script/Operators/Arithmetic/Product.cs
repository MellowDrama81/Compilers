using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Arithmetic
{
    public class Product : TransparentResolvable
    {
        [Nonterminal]
        public Product(Multiplication child) : base(child) { }

        [Nonterminal]
        public Product(Division child) : base(child) { }

        [Nonterminal]
        public Product(Factor child) : base(child) { }


    }
}

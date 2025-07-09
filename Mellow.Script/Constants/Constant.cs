using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class Constant : TransparentResolvable
    {
        [Nonterminal]
        public Constant(IntegerConstant child) : base(child)
        {
        }

        [Nonterminal]
        public Constant(NumberConstant child) : base(child)
        {
        }

        [Nonterminal]
        public Constant(CharacterConstant child) : base(child)
        {
        }

        [Nonterminal]
        public Constant(StringConstant child) : base(child)
        {
        }

        [Nonterminal]
        public Constant(TrueConstant child) : base(child)
        {
        }

        [Nonterminal]
        public Constant(FalseConstant child) : base(child)
        {
        }

        [Nonterminal]
        public Constant(NullConstant child) : base(child)
        {
        }

        [Nonterminal]
        public Constant(UndefinedConstant child) : base(child)
        {
        }
    }
}

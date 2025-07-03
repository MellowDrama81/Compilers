using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Brackets : TransparentResolvable
    {
        [Nonterminal]
        public Brackets([Terminal("(")] Token leftBracket, Sum child, [Terminal(")")] Token rightBracket) : base(child)
        {
            LeftBracket = leftBracket;
            RightBracket = rightBracket;
        }

        public Token LeftBracket { get; }
        public Token RightBracket { get; }

        public override string ToString() => $"({Child})";
    }
}

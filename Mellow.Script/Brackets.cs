using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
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
        public Brackets([Literal("(")] string leftBracket, Expression child, [Literal(")")] string rightBracket) : base(child)
        {
            LeftBracket = leftBracket;
            RightBracket = rightBracket;
        }

        public string LeftBracket { get; }
        public string RightBracket { get; }

        public override string ToString() => $"({Child})";
    }
}

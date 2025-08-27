using Mellow.Compilers;
using Mellow.Script.Operators.Arithmetic;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Brackets : IFactor
    {
        [Nonterminal]
        public Brackets([Literal("(")] Token leftBracket, IExpression child, [Literal(")")] Token rightBracket)
        {
            LeftBracket = leftBracket;
            Child = child;
            RightBracket = rightBracket;
        }

        public Token LeftBracket { get; }
        public IExpression Child { get; }
        public Token RightBracket { get; }

        public IValue Resolve(IValue context)
        {
            throw new NotImplementedException();
        }

        public override string ToString() => $"({Child})";
    }
}

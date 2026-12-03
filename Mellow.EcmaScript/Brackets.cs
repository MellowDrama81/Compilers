using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript
{
    public class Brackets : IFactor, INewCallee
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

        public IValue Resolve(Context context) => Child.Resolve(context);

        public override string ToString() => $"({Child})";
    }
}

using Mellow.Compilers;
using Mellow.Script.Constants;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Initialisers
{
    public class FunctionInitialiser : IConstant
    {
        [Nonterminal]
        public FunctionInitialiser([Literal("function")] Token keyword, [Literal("(")] Token leftBracket, [Separator(",")]Multiple<Token<Patterns.Identifier>, Token> argumentNames, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            LeftBracket = leftBracket;
            ArgumentNames = argumentNames;
            RightBracket = rightBracket;
            Body = body;
        }

        public Token Keyword { get; }
        public Token LeftBracket { get; }
        public Multiple<Token<Patterns.Identifier>, Token> ArgumentNames { get; }
        public Token RightBracket { get; }
        public Block Body { get; }

        public IValue Resolve(Context context) => new FunctionValue(context, ArgumentNames.Select(token => token.Value), Body);
    }
}

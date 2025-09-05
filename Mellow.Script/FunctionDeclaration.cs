using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class FunctionDeclaration : ExecutableResolvable
    {
        [Nonterminal]
        public FunctionDeclaration([Literal("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Separator(",")] Multiple<Token<Patterns.Identifier>, Token> argumentNames, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            Name = name;
            LeftBracket = leftBracket;
            ArgumentNames = argumentNames;
            RightBracket = rightBracket;
            Body = body;
        }

        public Token Keyword { get; }
        public Token<Patterns.Identifier> Name { get; }
        public Token LeftBracket { get; }
        public Multiple<Token<Patterns.Identifier>, Token> ArgumentNames { get; }
        public Token RightBracket { get; }
        public Block Body { get; }

        public override IValue Resolve(Context context)
        {
            FunctionValue function = new FunctionValue(context, ArgumentNames.Select(token => token.Value), Body);
            context.Add(Name.Value, function);
            return function;
        }
    }
}

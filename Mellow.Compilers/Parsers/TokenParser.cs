using Mellow.Compilers.Rules;
using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class TokenParser : BaseParser
    {
        private readonly ITokenBuilder tokenBuilder;
        private readonly int index, line, column;
        private readonly StringBuilder stringBuilder;
        private IMatcher matcher;        

        private readonly Rule? lookahead;

        public TokenParser(ITokenBuilder tokenBuilder, int index, IMatcher matcher, Rule? lookahead = null)
            : this(tokenBuilder, index, 0, 0, matcher, lookahead) { }

        public TokenParser(ITokenBuilder tokenBuilder, int index, int line, int column, IMatcher matcher, Rule? lookahead = null)
        {
            CostsNothing = true;
            this.tokenBuilder = tokenBuilder;
            this.index = index;
            this.line = line;
            this.column = column;
            this.matcher = matcher;
            this.lookahead = lookahead;
            stringBuilder = new StringBuilder();
        }
        protected override BaseParser[] Children => [];

        protected override void Write(char character)
        {
            matcher = matcher.Write(character);
            stringBuilder.Append(character);
        }

        protected override object ReadValue()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ: '{stringBuilder.ToString()}'");

            if (!matcher.Complete) throw new Exception("Not complete");
            return tokenBuilder.Build(index, line, column, stringBuilder.ToString());
        }

        protected override Rule? DetermineLookahead() => lookahead;

        public override string ToString() => "Token";

        protected override void PrepareChildren(ref ParserContext context)
        {
        }

        protected override ParserStatus DetermineStatus()
        {
            if(matcher.Complete) return ParserStatus.Complete;
            if(matcher.Valid) return ParserStatus.Valid;
            return ParserStatus.Invalid;
        }
    }
}

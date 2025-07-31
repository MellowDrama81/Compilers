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
        private readonly int index;
        private IMatcher matcher;        
        private StringBuilder stringBuilder;

        public TokenParser(int index, IMatcher matcher)
        {
            this.index = index;
            this.matcher = matcher;
            stringBuilder = new StringBuilder();
        }

        public override bool Valid => matcher.Valid;

        public override bool Complete => matcher.Complete;

        protected override void Update(ParserGeneration generation, SourceCharacter character)
        {
            matcher = matcher.Write(character.Value);
            stringBuilder.Append(character.Value);
        }

        public override object Read()
        {
            if(!matcher.Complete) throw new Exception("Not complete");
            return new Token(index, stringBuilder.ToString());
        }

    }
}

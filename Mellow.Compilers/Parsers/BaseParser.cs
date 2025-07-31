using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Security;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public abstract class BaseParser
    {
        private int lastIndex = -1;

        public abstract bool Valid { get; }
        public abstract bool Complete { get; }

        protected abstract void Update(ParserGeneration generation, SourceCharacter character);

        public void Write(ParserGeneration generation, SourceCharacter character)
        {
            if (character.Index == lastIndex) return;
            lastIndex = character.Index;
            Update(generation, character);
        }

        public abstract object Read();        
    }
}

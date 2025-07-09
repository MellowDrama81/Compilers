using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class TerminalMatcher : IMatcher
    {
        private Token? matched;

        public TerminalMatcher(TokenIdentifier identifier)
        {
            Identifier = identifier;
            Valid = true;
            Complete = false;
        }

        public bool Valid { get; private set; }

        public bool Complete { get; private set; }

        public TokenIdentifier Identifier { get; }

        public void Write(MatcherGeneration generation, Token token)
        {
            if (Valid && !Complete && token.Identifier.Equals(Identifier))
            {
                matched = token;
                Complete = true;
            }
            else
            {
                Valid = false;
                Complete = false;
                matched = null;
            }
        }

        public object Read()
        {
            if (matched is null) throw new Exception("Not complete");

            return matched;
        }
    }
}

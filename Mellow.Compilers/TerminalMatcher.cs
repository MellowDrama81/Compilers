using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class TerminalMatcher : IMatcher
    {
        private Token? matched;

        public TerminalMatcher(string terminal)
        {
            Console.WriteLine($"TerminalMatcher({terminal})");
            Terminal = terminal;
            Valid = true;
            Complete = false;
        }

        public bool Valid { get; private set; }

        public bool Complete { get; private set; }

        public string Terminal { get; }

        public void Write(MatcherGeneration generation, Token token)
        {
            if(Valid && !Complete && token.Type.Equals(Terminal))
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class WhitespacePattern : RepeatPattern
    {
        public WhitespacePattern() : base(WhitespaceCharacter) { }
    }
}

using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class RepeatPattern : Pattern
    {
        public RepeatPattern(Pattern pattern)
        {
            Pattern = pattern;
        }

        public Pattern Pattern { get; }

        public override IReader CreateReader() => new RepeatReader(Pattern);
    }
}

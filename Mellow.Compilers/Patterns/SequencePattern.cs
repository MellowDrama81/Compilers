using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class SequencePattern : Pattern
    {
        private readonly Pattern[] patterns;

        public SequencePattern(IEnumerable<Pattern> patterns)
        {
            this.patterns = patterns.ToArray();
        }

        public SequencePattern(params Pattern[] patterns) : this(patterns.AsEnumerable()) { }

        public override IReader CreateReader() => new SequenceReader(this.patterns);
    }
}

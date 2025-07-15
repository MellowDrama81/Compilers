using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class AnyPattern : Pattern
    {
        private readonly Pattern[] patterns;

        public AnyPattern(IEnumerable<Pattern> patterns)
        {
            this.patterns = patterns.ToArray();
        }

        public AnyPattern(params Pattern[] patterns) : this(patterns.AsEnumerable()) { }

        public override IReader CreateReader() => new AnyReader(patterns.Select(x => x.CreateReader()));
    }
}

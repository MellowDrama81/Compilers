using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class AnyPattern : Pattern
    {
        public AnyPattern(IEnumerable<Pattern> patterns) : base(AnyMatcher.Create(patterns.Select(pattern => pattern.Matcher))) { }
        public AnyPattern(params Pattern[] patterns) : this(patterns.AsEnumerable()) { }
    }
}

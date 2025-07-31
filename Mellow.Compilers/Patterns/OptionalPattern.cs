using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class OptionalPattern : Pattern
    {
        public OptionalPattern(Pattern pattern) : base(OptionalMatcher.Create(pattern.Matcher)) { }
    }
}

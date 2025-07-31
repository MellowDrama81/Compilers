using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class RepeatPattern : Pattern
    {
        public RepeatPattern(Pattern pattern) : base(RepeatMatcher.Create(pattern.Matcher)) { }
    }
}

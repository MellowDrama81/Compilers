using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public static class MatcherExtensions
    {
        public static IMatcher Repeat(this IMatcher matcher) => RepeatMatcher.Create(matcher);
        public static IMatcher Optional(this IMatcher matcher) => OptionalMatcher.Create(matcher);
        public static IMatcher Then(this IMatcher head, IMatcher tail) => SequenceMatcher.Create(head, tail);
        public static IMatcher Or(this IMatcher matcher, IMatcher other) => AnyMatcher.Create(matcher, other);
    }
}

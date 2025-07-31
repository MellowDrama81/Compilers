using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class SequencePattern : Pattern
    {
        public SequencePattern(IEnumerable<Pattern> patterns) : base(CreateMatcher(patterns)) { }
        public SequencePattern(params Pattern[] patterns) : base(CreateMatcher(patterns)) { }

        private static IMatcher CreateMatcher(IEnumerable<Pattern> patterns) => CreateMatcher(patterns.GetEnumerator());

        public static IMatcher CreateMatcher(IEnumerator<Pattern> patterns)
        {
            if (patterns.MoveNext())
                return SequenceMatcher.Create(patterns.Current.Matcher, CreateMatcher(patterns));

            return CompleteMatcher.Instance;
        }
    }
}

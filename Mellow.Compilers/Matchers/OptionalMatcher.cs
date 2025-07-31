using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class OptionalMatcher : IMatcher, IEquatable<OptionalMatcher>
    {
        private OptionalMatcher(IMatcher matcher)
        {
            Matcher = matcher;
        }

        public bool Complete => true;

        public bool Valid => true;

        public IMatcher Matcher { get; }

        public IMatcher Write(char character) => Matcher.Write(character);

        public static IMatcher Create(IMatcher matcher)
        {
            if (matcher is OptionalMatcher || matcher is CompleteMatcher) return matcher;
            if (matcher is InvalidMatcher) return CompleteMatcher.Instance;
            return new OptionalMatcher(matcher);
        }

        public bool Equals(OptionalMatcher? other) => other is not null && Matcher.Equals(other.Matcher);

        public override bool Equals(object? obj) => Equals(obj as OptionalMatcher);
        public override int GetHashCode() => 1 ^ Matcher.GetHashCode();

        public bool Equals(IMatcher? other) => Equals(other as OptionalMatcher);
    }
}

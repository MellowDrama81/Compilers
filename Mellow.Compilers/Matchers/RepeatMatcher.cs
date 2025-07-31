using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class RepeatMatcher : IMatcher, IEquatable<RepeatMatcher>
    {
        private RepeatMatcher(IMatcher matcher) 
        {
            Matcher = matcher;
        }

        public IMatcher Matcher { get; }

        public bool Complete => false;
        public bool Valid => true;

        private IEnumerable<IMatcher> ExpandResult(IMatcher matcher)
        {
            yield return matcher;
            yield return SequenceMatcher.Create(matcher, this);
        } 

        public IMatcher Write(char character)
        {
            IMatcher result = Matcher.Write(character);
            return AnyMatcher.Create(result, SequenceMatcher.Create(result, this));
        }

        public static IMatcher Create(IMatcher matcher)
        {
            if (matcher is RepeatMatcher || matcher is CompleteMatcher || matcher is InvalidMatcher) return matcher;
            
            if(matcher is OptionalMatcher optionalMatcher)
            {
                return OptionalMatcher.Create(RepeatMatcher.Create(optionalMatcher.Matcher));
            }

            return new RepeatMatcher(matcher);
        }

        public bool Equals(RepeatMatcher? other) => other is not null && Matcher.Equals(other.Matcher);

        public override bool Equals(object? obj) => Equals(obj as RepeatMatcher);

        public override int GetHashCode() => 2 ^ Matcher.GetHashCode();

        public bool Equals(IMatcher? other) => Equals(other as RepeatMatcher);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    /// <summary>
    /// Matches anything <see cref="Include"/> matches, except text that <see cref="Exclude"/> also matches.
    /// For example, identifiers except keywords.
    /// </summary>
    /// <remarks>
    /// Like the other matchers, completeness is never reported by this matcher itself: it is lifted into an
    /// <see cref="OptionalMatcher"/> or <see cref="CompleteMatcher"/> by <see cref="Create"/>, so sequences and
    /// alternatives built on top of it see the normalised form they expect.
    /// </remarks>
    public class ExceptMatcher : IMatcher, IEquatable<ExceptMatcher>
    {
        private ExceptMatcher(IMatcher include, IMatcher exclude)
        {
            Include = include;
            Exclude = exclude;
        }

        public IMatcher Include { get; }
        public IMatcher Exclude { get; }

        public bool Complete => false;
        public bool Valid => true;

        public IMatcher Write(char character) => Create(Include.Write(character), Exclude.Write(character));

        public static IMatcher Create(IMatcher include, IMatcher exclude)
        {
            if (include is InvalidMatcher) return InvalidMatcher.Instance;
            // Nothing left to exclude.
            if (exclude is InvalidMatcher) return include;

            if (include is CompleteMatcher)
                return exclude.Complete ? InvalidMatcher.Instance : CompleteMatcher.Instance;

            if (include is OptionalMatcher optionalInclude)
            {
                // The empty continuation is allowed unless the excluded text is also complete here.
                IMatcher rest = Create(optionalInclude.Matcher, exclude);
                return exclude.Complete ? rest : OptionalMatcher.Create(rest);
            }

            return new ExceptMatcher(include, exclude);
        }

        public bool Equals(ExceptMatcher? other) => other is not null && Include.Equals(other.Include) && Exclude.Equals(other.Exclude);
        public override bool Equals(object? obj) => Equals(obj as ExceptMatcher);
        public override int GetHashCode() => HashCode.Combine(3, Include, Exclude);
        public bool Equals(IMatcher? other) => Equals(other as ExceptMatcher);
    }
}

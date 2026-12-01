using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using Mellow.Compilers.Extensions;

namespace Mellow.Compilers.Matchers
{
    public class AnyMatcher : IMatcher, IEquatable<AnyMatcher>
    {
        private readonly HashSet<IMatcher> matchers;
        private AnyMatcher(HashSet<IMatcher> matchers)
        {
            this.matchers = matchers;
        }

        public bool Complete => false;
        public bool Valid => true;

        public IEnumerable<IMatcher> Matchers
        {
            get
            {
                foreach (var matcher in matchers)
                    yield return matcher;
            }
        }

        public IMatcher Write(char character)
        {
            return AnyMatcher.Create(matchers.Select(matcher => matcher.Write(character)));
        }

        public static IMatcher Create(params IMatcher[] matchers)
        {
            return Create(matchers.AsEnumerable());
        }

        public static IMatcher Create(IEnumerable<IMatcher> matchers)
        { 
            HashSet<IMatcher> expanded = new HashSet<IMatcher>();

            bool optional = false;
            foreach(IMatcher matcher in matchers)
            {
                if(matcher is CompleteMatcher)
                {
                    optional = true;
                }
                else if(matcher is OptionalMatcher optionalMatcher)
                {
                    optional = true;
                    expanded.Add(optionalMatcher.Matcher);
                }
                else if(matcher is AnyMatcher anyMatcher)
                {
                    expanded.UnionWith(anyMatcher.matchers);
                }
                else if(matcher is not InvalidMatcher)
                {
                    expanded.Add(matcher);
                }
            }

            IMatcher result;

            if (expanded.Count == 0) result = InvalidMatcher.Instance;
            else if (expanded.Count == 1) result = expanded.First();
            else result = new AnyMatcher(expanded);

            if(optional) return OptionalMatcher.Create(result);

            return result;
        }

        public bool Equals(AnyMatcher? other) =>
            ReferenceEquals(this, other) ||
            other is not null && GetHashCode() == other.GetHashCode() && matchers.SetEquals(other.matchers);

        public override bool Equals(object? obj) => Equals(obj as AnyMatcher);

        // Matchers are immutable, and parser lookups hash the same ones over and over, so the hash is worked out once.
        private int? hashCode;

        // Order-independent, since the matchers are a set: a sum of each one's hash, mixed so that it isn't just a sum.
        public override int GetHashCode()
        {
            if (hashCode is int cached) return cached;

            int sum = 0;
            foreach (IMatcher matcher in matchers)
                sum += HashCode.Combine(matcher.GetHashCode());
            hashCode = HashCode.Combine(7, sum);
            return hashCode.Value;
        }

        public bool Equals(IMatcher? other) => Equals(other as AnyMatcher);
    }
}

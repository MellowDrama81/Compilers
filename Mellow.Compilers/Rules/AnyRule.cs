using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class AnyRule : Rule, IEquatable<AnyRule>
    {
        HashSet<Rule> rules;

        public AnyRule(IEnumerable<Rule> rules)
        {
            this.rules = new HashSet<Rule>(rules);
        }

        public AnyRule(params Rule[] rules)
        {
            this.rules = new HashSet<Rule>(rules);
        }

        public override bool Matches(char value) => rules.Any(rule => rule.Matches(value));

        public bool Equals(AnyRule? other) =>
            ReferenceEquals(this, other) ||
            other is not null && GetHashCode() == other.GetHashCode() && rules.SetEquals(other.rules);

        public override bool Equals(Rule? other) => Equals(other as AnyRule);

        public override bool Equals(object? obj) => Equals(obj as AnyRule);

        // Rules are immutable, and keyword lookaheads are hashed for every parse path, so the hash is worked out once.
        private int? hashCode;

        // Order-independent, since the rules are a set.
        public override int GetHashCode()
        {
            if (hashCode is int cached) return cached;

            int sum = 0;
            foreach (Rule rule in rules)
                sum += HashCode.Combine(rule.GetHashCode());
            hashCode = HashCode.Combine(11, sum);
            return hashCode.Value;
        }
    }
}

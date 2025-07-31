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

        public bool Equals(AnyRule? other) => other is not null && rules.SetEquals(other.rules);

        public override bool Equals(Rule? other) => Equals(other as AnyRule);

        public override bool Equals(object? obj) => Equals(obj as AnyRule);

        public override int GetHashCode()
        {
            IEnumerable<int> hashCodes = rules.Select(rule => rule.GetHashCode()).Order();
            HashCode result = new HashCode();
            foreach (int hashCode in hashCodes)
                result.Add(hashCode);
            return result.ToHashCode();
        }
    }
}

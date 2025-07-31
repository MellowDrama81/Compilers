using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class NotRule : Rule, IEquatable<NotRule>
    {
        public Rule Rule { get; }

        public NotRule(Rule rule)
        {
            Rule = rule;
        }

        public override bool Matches(char value) => !Rule.Matches(value);
        public bool Equals(NotRule? other) => other is not null && Rule.Equals(other.Rule);
        public override bool Equals(Rule? other) => Equals(other as NotRule);
        public override bool Equals(object? obj) => Equals(obj as NotRule);
        public override int GetHashCode() => ~Rule.GetHashCode();

    }
}

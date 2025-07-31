using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class WildcardRule : Rule, IEquatable<WildcardRule>
    {
        private WildcardRule() { }
        public override bool Matches(char value) => true;

        public static WildcardRule Instance = new WildcardRule();

        public bool Equals(WildcardRule? other) => other is not null;

        public override bool Equals(object? obj) => obj is WildcardRule;
        public override int GetHashCode() => 8;
        public override bool Equals(Rule? other) => other is WildcardRule;
    }
}

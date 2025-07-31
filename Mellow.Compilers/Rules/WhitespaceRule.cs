using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class WhitespaceRule : Rule, IEquatable<WhitespaceRule>
    {
        private WhitespaceRule() { }
        public override bool Matches(char value) => Char.IsWhiteSpace(value);


        public bool Equals(WhitespaceRule? other) => other is not null;
        public override bool Equals(object? obj) => obj is WhitespaceRule;
        public override int GetHashCode() => 4;
        public override bool Equals(Rule? other) => other is WhitespaceRule;
        public static WhitespaceRule Instance { get; } = new WhitespaceRule();
    }
}

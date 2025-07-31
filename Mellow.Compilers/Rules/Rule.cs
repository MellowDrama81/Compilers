using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public abstract class Rule : IEquatable<Rule>
    {
        public abstract bool Matches(char value);
        public abstract bool Equals(Rule? other);

        public static CharacterRule Character(char value) => new CharacterRule(value);
        public static NotRule Not(Rule rule) => new NotRule(rule);
        public static AnyRule Any(IEnumerable<Rule> rules) => new AnyRule(rules);
        public static AnyRule Any(params Rule[] rules) => new AnyRule(rules);
        public static LetterRule Letter { get; } = LetterRule.Instance;
        public static DigitRule Digit { get; } = DigitRule.Instance;
        public static LetterOrDigitRule LetterOrDigit { get; } = LetterOrDigitRule.Instance;
        public static WhitespaceRule Whitespace { get; } = WhitespaceRule.Instance;
        public static WildcardRule Wildcard { get; } = WildcardRule.Instance;   
        

        public static implicit operator Rule(char value) => Character(value);
    }
}

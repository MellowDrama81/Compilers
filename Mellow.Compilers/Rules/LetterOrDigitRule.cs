using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class LetterOrDigitRule : Rule, IEquatable<LetterOrDigitRule>
    {
        private LetterOrDigitRule() { }
        public bool Equals(LetterOrDigitRule? other) => other is LetterOrDigitRule;
        public override bool Equals(object? obj) => obj is LetterOrDigitRule;
        public override int GetHashCode() => 48;

        public override bool Equals(Rule? other) => other is LetterOrDigitRule;

        public override bool Matches(char value) => Char.IsLetterOrDigit(value);

        public static LetterOrDigitRule Instance { get; } = new LetterOrDigitRule();
    }
}

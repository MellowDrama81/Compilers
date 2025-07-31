using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class DigitRule : Rule, IEquatable<DigitRule>
    {
        private DigitRule() { }
        public override bool Matches(char value) => Char.IsDigit(value);


        public bool Equals(DigitRule? other) => other is not null;
        public override bool Equals(object? obj) => obj is DigitRule;
        public override int GetHashCode() => 32;
        public override bool Equals(Rule? other) => other is DigitRule;
        public static DigitRule Instance { get; } = new DigitRule();
    }
}

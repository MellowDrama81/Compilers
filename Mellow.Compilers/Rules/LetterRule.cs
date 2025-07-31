using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class LetterRule : Rule, IEquatable<LetterRule>
    {
        private LetterRule() { }
        public override bool Matches(char value) => Char.IsLetter(value);


        public bool Equals(LetterRule? other) => other is not null;
        public override bool Equals(object? obj) => obj is LetterRule;
        public override int GetHashCode() => 16;
        public override bool Equals(Rule? other) => other is LetterRule;
        public static LetterRule Instance { get; } = new LetterRule();
    }
}

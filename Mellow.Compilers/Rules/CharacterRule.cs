using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Rules
{
    public class CharacterRule : Rule, IEquatable<CharacterRule>
    {
        public CharacterRule(char value)
        {
            Value = value;
        }

        public char Value { get; }

        public bool Equals(CharacterRule? other) => other is not null && Value == other.Value;

        public override bool Matches(char value) => Value == value;

        public override bool Equals(Rule? other) => Equals(other as CharacterRule);

        public override bool Equals(object? obj) => Equals(obj as CharacterRule);
        public override int GetHashCode() => Value.GetHashCode();
    }
}

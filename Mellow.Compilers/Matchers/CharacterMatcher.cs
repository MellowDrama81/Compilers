using Mellow.Compilers.Rules;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class CharacterMatcher : IMatcher, IEquatable<CharacterMatcher>
    {
        private CharacterMatcher(Rule test)
        {
            Test = test;
        }

        public Rule Test { get; }
        public bool Complete => false;
        public bool Valid => true;

        public IMatcher Write(char character)
        {
            if(Test.Matches(character)) 
                return CompleteMatcher.Instance;
            else
                return InvalidMatcher.Instance;
        }

        public static IMatcher Create(Rule rule) => new CharacterMatcher(rule);

        public bool Equals(CharacterMatcher? other) => other is not null && Test.Equals(other.Test);

        public override bool Equals(object? obj) => Equals(obj as CharacterMatcher);

        public override int GetHashCode() => Test.GetHashCode();

        public bool Equals(IMatcher? other) => Equals(other as CharacterMatcher);
    }
}

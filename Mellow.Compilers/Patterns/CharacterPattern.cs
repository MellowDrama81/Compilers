using Mellow.Compilers.Matchers;
using Mellow.Compilers.Rules;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class CharacterPattern : Pattern
    {
        public CharacterPattern(char value) : base(CharacterMatcher.Create(new CharacterRule(value))) { }
        public CharacterPattern(Rule rule) : base(CharacterMatcher.Create(rule)) { }
    }
}

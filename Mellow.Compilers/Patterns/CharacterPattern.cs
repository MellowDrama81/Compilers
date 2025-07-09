using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class CharacterPattern : Pattern
    {
        public CharacterPattern(char value)
        {
            Value = value;
        }

        public char Value { get; }

        public override IReader CreateReader() => new CharacterReader(Value);
    }
}

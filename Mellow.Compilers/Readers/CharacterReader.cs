using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class CharacterReader : SingleReader
    {
        public CharacterReader(char value)
        {
            Value = value;
        }

        public char Value { get; }

        protected override bool Check(char value) => value == Value;
    }
}

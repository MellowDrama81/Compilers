using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class CharacterValue : IValue
    {
        public CharacterValue(char value)
        {
            Value = value;
        }

        public char Value { get; }

        public IValue this[IValue key]
        {
            get
            {
                return UndefinedValue.Instance;
            }
            set
            {
                throw new Exception();
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public struct SourceCharacter
    {
        public SourceCharacter(int index, char value)
        {
            Index = index;
            Value = value;
        }

        public int Index { get; }
        public char Value { get; }
    }
}

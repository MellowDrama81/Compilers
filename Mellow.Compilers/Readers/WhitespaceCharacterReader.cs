using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class WhitespaceCharacterReader : SingleReader
    {
        protected override bool Check(char value) => Char.IsWhiteSpace(value);
    }
}

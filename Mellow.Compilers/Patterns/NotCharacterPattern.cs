using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class NotCharacterPattern : Pattern
    {
        private char[] values;
        public NotCharacterPattern(IEnumerable<char> values) 
        {
            this.values = values.ToArray();
        }

        public override IReader CreateReader() => new NotCharacterReader(values);
    }
}

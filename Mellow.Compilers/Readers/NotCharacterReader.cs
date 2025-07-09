using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class NotCharacterReader : SingleReader
    {
        HashSet<char> values;
        public NotCharacterReader(IEnumerable<char> values) 
        { 
            this.values = new HashSet<char>(values);
        }

        protected override bool Check(char value) => !values.Contains(value);
    }
}

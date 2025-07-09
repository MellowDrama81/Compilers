using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Readers
{
    public class WildcardReader : SingleReader
    {
        protected override bool Check(char value) => true;
    }
}

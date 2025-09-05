using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.External
{
    public class StringPrototype
    {
        private StringPrototype() { }
        public static StringPrototype Instance { get; } = new StringPrototype();
    }
}

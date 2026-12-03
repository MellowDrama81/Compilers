using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
{
    public class NumberPrototype
    {
        private NumberPrototype() { }
        public static NumberPrototype Instance { get; } = new NumberPrototype();
    }
}

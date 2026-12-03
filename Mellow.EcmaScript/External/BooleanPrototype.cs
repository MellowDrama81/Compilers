using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
{
    public class BooleanPrototype
    {
        private BooleanPrototype() { }

        public static BooleanPrototype Instance { get; } = new BooleanPrototype();
    }
}

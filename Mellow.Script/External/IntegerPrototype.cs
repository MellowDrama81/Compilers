using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.External
{
    public class IntegerPrototype
    {
        private IntegerPrototype() { }

        public static IntegerPrototype Instance { get; } = new IntegerPrototype();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
{
    public class ObjectPrototype
    {
        private ObjectPrototype() { }
        public static ObjectPrototype Instance { get; } = new ObjectPrototype();
    }
}

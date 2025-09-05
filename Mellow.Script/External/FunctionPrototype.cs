using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.External
{
    public class FunctionPrototype
    {
        private FunctionPrototype() { }



        public static FunctionPrototype Instance { get; } = new FunctionPrototype();
    }
}

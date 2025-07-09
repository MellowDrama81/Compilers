using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class UndefinedValue : IValue
    {
        private UndefinedValue() { }

        public static UndefinedValue Instance { get; } = new UndefinedValue();

        public IValue this[IValue key]
        {
            get { throw new Exception(); }
            set { throw new Exception(); }
        }
    }
}

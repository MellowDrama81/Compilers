using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class IntegerValue : IValue
    {
        public IntegerValue(long value)
        {
            Value = value;
        }

        public IValue this[IValue key]
        {
            get
            {
                return UndefinedValue.Instance;
            }
            set
            {
                throw new Exception();
            }
        }

        public long Value { get; }

        public override string ToString() => Value.ToString();
    }
}

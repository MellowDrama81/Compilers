using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class NumberValue : IValue
    {
        public NumberValue(double value)
        {
            Value = value;
        }

        public double Value { get; }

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

        public override string ToString() => Value.ToString();
    }
}

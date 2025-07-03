using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class NumberValue : IValue
    {
        public NumberValue(double value)
        {
            Value = value;
        }

        public double Value { get; }

        public override string ToString() => Value.ToString();
    }
}

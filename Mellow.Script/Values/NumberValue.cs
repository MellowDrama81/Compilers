using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class NumberValue : IValue, IEquatable<NumberValue>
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
                if (key is StringValue name) return Builtins.NumberMethods.Get(name.Value);
                return UndefinedValue.Instance;
            }
            set
            {
                throw new Exception("Numbers have no settable properties");
            }
        }
        public bool Equals(NumberValue? other) => other is not null && Value == other.Value;
        public override bool Equals(object? obj) => Equals(obj as NumberValue);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString();
        public bool Equals(IValue? other) => Equals(other as NumberValue);
    }
}

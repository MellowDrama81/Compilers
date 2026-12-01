using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class IntegerValue : IValue, IEquatable<IntegerValue>
    {
        public IntegerValue(long value)
        {
            Value = value;
        }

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

        public long Value { get; }
        public bool Equals(IntegerValue? other) => other is not null && Value == other.Value;
        public override bool Equals(object? obj) => Equals(obj as IntegerValue);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public bool Equals(IValue? other) => Equals(other as IntegerValue);
    }
}

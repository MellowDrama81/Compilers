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
                return UndefinedValue.Instance;
            }
            set
            {
                throw new Exception();
            }
        }

        public long Value { get; }
        public bool Equals(IntegerValue? other) => other is not null && Value == other.Value;
        public override bool Equals(object? obj) => Equals(obj as IntegerValue);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString();
        public bool Equals(IValue? other) => Equals(other as IntegerValue);
    }
}

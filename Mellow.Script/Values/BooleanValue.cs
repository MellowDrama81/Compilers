using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class BooleanValue : IValue, IEquatable<BooleanValue>
    {
        private BooleanValue(bool value)
        {
            Value = value;
        }

        public bool Value { get; }

        public static BooleanValue True { get; } = new BooleanValue(true);
        public static BooleanValue False { get; } = new BooleanValue(false);

        public IValue this[IValue key]
        {
            get { return UndefinedValue.Instance; }
            set { throw new Exception(); }
        }

        public static BooleanValue From(bool value) => value ? True : False;

        public bool Equals(BooleanValue? other) => other is not null && other.Value == this.Value;
        public override bool Equals(object? obj) => Equals(obj as BooleanValue);
        public override int GetHashCode() => Value.GetHashCode();

        public bool Equals(IValue? other) => Equals(other as BooleanValue);
    }
}

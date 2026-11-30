using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class CharacterValue : IValue, IEquatable<CharacterValue>
    {
        public CharacterValue(char value)
        {
            Value = value;
        }

        public char Value { get; }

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

        public bool Equals(CharacterValue? other) => other is not null && Value == other.Value;
        public override bool Equals(object? obj) => Equals(obj as CharacterValue);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString();
        public bool Equals(IValue? other) => Equals(other as CharacterValue);
    }
}

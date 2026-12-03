using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public class CharacterValue : IIterable, IEquatable<CharacterValue>
    {
        /// <summary>Itself, as a one-character string.</summary>
        public IEnumerable<IValue> Iterate() => new IValue[] { new StringValue(Value.ToString()) };

        public CharacterValue(char value)
        {
            Value = value;
        }

        public char Value { get; }

        public IValue this[IValue key]
        {
            get
            {
                // A character behaves as a one-character string.
                return key is StringValue or SymbolValue ? Realm.Current.StringPrototype.Get(key, this) : UndefinedValue.Instance;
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

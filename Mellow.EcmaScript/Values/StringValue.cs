using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public class StringValue : IIterable, IEquatable<StringValue>
    {
        /// <summary>
        /// The characters as one-character strings. As in JavaScript, it steps through whole code points, so an emoji
        /// stored as two UTF-16 halves is one item.
        /// </summary>
        public IEnumerable<IValue> Iterate()
        {
            for (int index = 0; index < Value.Length; index++)
            {
                int size = char.IsHighSurrogate(Value[index]) && index + 1 < Value.Length && char.IsLowSurrogate(Value[index + 1]) ? 2 : 1;
                yield return new StringValue(Value.Substring(index, size));
                index += size - 1;
            }
        }

        public StringValue(string value)
        {
            Value = value;
        }

        public string Value { get; }

        public IValue this[IValue key]
        {
            get
            {
                if (key is StringValue stringKey)
                {
                    switch (stringKey.Value)
                    {
                        case "length":
                            return new IntegerValue(Value.Length);
                    }

                    // The methods are on String.prototype, which scripts can add to (see Realm).
                    return Realm.Current.StringPrototype.Get(key, this);
                }
                if (key is SymbolValue) return Realm.Current.StringPrototype.Get(key, this);
                else if (key is IntegerValue integerKey)
                {
                    long index = integerKey.Value;
                    // As in JavaScript, a string's elements are one-character strings.
                    if(index >= 0 && index < Value.Length)
                        return new StringValue(Value[(int)index].ToString());
                }

                return UndefinedValue.Instance;
            }
            set { throw new Exception(); }
        }


        public bool Equals(StringValue? other) => other is not null && Value == other.Value;
        public override bool Equals(object? obj) => Equals(obj as StringValue);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value;
        public bool Equals(IValue? other) => Equals(other as StringValue);
    }
}

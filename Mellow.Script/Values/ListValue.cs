using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class ListValue : IIterable
    {
        /// <summary>
        /// The elements, read live by index as in JavaScript: elements added during a <c>for…of</c> are visited, and
        /// removing elements ends the loop sooner.
        /// </summary>
        public IEnumerable<IValue> Iterate()
        {
            for (int index = 0; index < values.Count; index++) yield return values[index];
        }

        private readonly List<IValue> values = new List<IValue>();

        /// <summary>
        /// Named properties besides the elements, such as <c>index</c> and <c>groups</c> on a regular expression match.
        /// They're read-only and aren't printed.
        /// </summary>
        internal Dictionary<string, IValue>? Extra { get; set; }

        /// <summary>The underlying elements, for built-in methods that change the list in place.</summary>
        internal List<IValue> Items => values;

        public ListValue() 
        {
            values = new List<IValue>();
        }

        public ListValue(IEnumerable<IValue> values)
        {
            this.values = values.ToList();
        }

        public IValue this[IValue key] 
        { 
            get
            {                
                if(key is StringValue stringKey)
                {
                    switch (stringKey.Value)
                    {
                        case "length":
                            return new IntegerValue(values.Count);
                    }

                    if (Extra is not null && Extra.TryGetValue(stringKey.Value, out IValue? extra)) return extra;

                    // The methods are on Array.prototype, which scripts can add to (see Realm).
                    return Realm.Current.ArrayPrototype.Get(key, this);
                }
                if (key is SymbolValue) return Realm.Current.ArrayPrototype.Get(key, this);
                else if (key is IntegerValue integerKey)
                {
                    return this[(int)integerKey.Value];
                }

                return UndefinedValue.Instance;
            }
            
            set
            {
                if (key is StringValue stringKey)
                {
                    switch (stringKey.Value)
                    {
                        case "length":
                            LengthValue = value;
                            break;
                    }

                }
                else if (key is IntegerValue integerKey)
                {
                    this[(int)integerKey.Value] = value;
                }
            }
        }

        public IValue this[int index]
        {
            get
            {
                if (index >= 0 && index < values.Count)
                    return values[index];

                return UndefinedValue.Instance;
            }

            set
            {
                if (index < 0) throw new ArgumentOutOfRangeException("index");
                if (index >= values.Count) Length = index + 1;
                values[index] = value;
            }
        }

        public IValue LengthValue
        {
            get
            {
                return new IntegerValue(Length);
            }

            set
            {
                if (value is not IntegerValue integerValue) throw new Exception("length must be an integer");
                Length = (int)integerValue.Value;
            }
        }

        public int Length
        {
            get
            {
                return values.Count;
            }

            set
            {
                if (value < 0) throw new Exception();

                if (value < values.Count) values.RemoveRange(value, values.Count - value);
                else if (value > values.Count) values.AddRange(Enumerable.Repeat(NullValue.Instance, value - values.Count));
            }
        }

        public bool Equals(IValue? other) => other == this;

        public override string ToString() =>
            ValueFormatter.FormatContainer(this, "[", "]", "[...]", values.Select(ValueFormatter.FormatNested));
    }
}

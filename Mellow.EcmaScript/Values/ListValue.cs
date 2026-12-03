using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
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

        /// <summary>What <c>Object.preventExtensions</c>, <c>Object.seal</c> or <c>Object.freeze</c> has done to the list.</summary>
        internal ListIntegrity Integrity { get; set; }

        /// <summary>
        /// Throws the <c>TypeError</c> JavaScript's strict mode gives if the list may not change as described: a list
        /// that isn't extensible can't grow, a sealed one can't shrink either, and a frozen one can't change at all.
        /// </summary>
        internal void CheckChange(bool adds, bool removes, bool writes)
        {
            if (Integrity == ListIntegrity.None) return;
            if (adds) throw new ScriptException(new ErrorValue("TypeError", $"Cannot add property {values.Count}, object is not extensible"));
            if (removes && Integrity >= ListIntegrity.Sealed) throw new ScriptException(new ErrorValue("TypeError", $"Cannot delete property '{values.Count - 1}' of [object Array]"));
            if (writes && Integrity == ListIntegrity.Frozen) throw new ScriptException(new ErrorValue("TypeError", "Cannot assign to read only property of a frozen array"));
        }

        /// <summary><c>Object.getOwnPropertyDescriptor</c> for an index or <c>length</c>.</summary>
        internal IValue DescribeProperty(IValue key)
        {
            IValue value;
            bool isLength = key is StringValue { Value: "length" };
            if (isLength) value = new IntegerValue(values.Count);
            else
            {
                long? index = key switch
                {
                    IntegerValue integer => integer.Value,
                    StringValue text when long.TryParse(text.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long parsed)
                        && parsed.ToString(System.Globalization.CultureInfo.InvariantCulture) == text.Value => parsed,
                    _ => null,
                };
                if (index is not long i || i < 0 || i >= values.Count) return UndefinedValue.Instance;
                value = values[(int)i];
            }
            ObjectValue descriptor = Realm.NewObject();
            descriptor[new StringValue("value")] = value;
            descriptor[new StringValue("writable")] = BooleanValue.From(Integrity != ListIntegrity.Frozen);
            descriptor[new StringValue("enumerable")] = BooleanValue.From(!isLength);
            descriptor[new StringValue("configurable")] = BooleanValue.From(!isLength && Integrity < ListIntegrity.Sealed);
            return descriptor;
        }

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
                // -0 is index 0, as in JavaScript.
                else if (key is NumberValue { Value: 0 })
                {
                    return this[0];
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
                else if (key is NumberValue { Value: 0 })
                {
                    this[0] = value;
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
                CheckChange(adds: index >= values.Count, removes: false, writes: true);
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
                CheckChange(adds: value > values.Count, removes: value < values.Count, writes: false);

                if (value < values.Count) values.RemoveRange(value, values.Count - value);
                else if (value > values.Count) values.AddRange(Enumerable.Repeat(NullValue.Instance, value - values.Count));
            }
        }

        public bool Equals(IValue? other) => other == this;

        public override string ToString() =>
            ValueFormatter.FormatContainer(this, "[", "]", "[...]", values.Select(ValueFormatter.FormatNested));
    }

    /// <summary>How far a list has been locked: see <see cref="ListValue.CheckChange"/>.</summary>
    internal enum ListIntegrity { None, NoExtensions, Sealed, Frozen }
}

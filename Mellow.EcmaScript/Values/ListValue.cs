using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
{
    public partial class ListValue : IIterable
    {
        internal static IValue Hole { get; } = new ArrayHole();

        /// <summary>
        /// The elements, read live by index as in JavaScript: elements added during a <c>for…of</c> are visited, and
        /// removing elements ends the loop sooner.
        /// </summary>
        public IEnumerable<IValue> Iterate()
        {
            if (IsExotic)
            {
                for (uint index = 0; index < ArrayLength; index++) yield return Get(IndexKey(index), this);
                yield break;
            }
            for (int index = 0; index < values.Count; index++) yield return this[index];
        }

        private bool HasDenseIndex(long index) => index >= 0 && index < values.Count && !ReferenceEquals(values[(int)index], Hole);
        internal bool HasIndex(long index) => HasDenseIndex(index) ||
            index >= 0 && index < uint.MaxValue && elements?.ContainsKey((uint)index) == true;

        internal IEnumerable<int> OwnIndices => Enumerable.Range(0, values.Count).Where(index => HasDenseIndex(index));

        internal bool HasProperty(int index) => HasIndex(index) || PropertyAccess.IsObject(ArrayPrototype) && Operations.In(
            new StringValue(index.ToString(System.Globalization.CultureInfo.InvariantCulture)), ArrayPrototype);

        internal bool DeleteIndex(long index)
        {
            if (!HasIndex(index)) return true;
            if (Integrity >= ListIntegrity.Sealed) return false;
            values[(int)index] = Hole;
            return true;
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
        internal PropertyDescriptor? GetOwnDescriptor(IValue key)
        {
            if (IsExotic) return ArrayDescriptor(key);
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
                if (index is not long i || !HasIndex(i)) return null;
                value = values[(int)i];
            }
            return new PropertyDescriptor(!isLength, !isLength && Integrity < ListIntegrity.Sealed,
                value, Integrity != ListIntegrity.Frozen);
        }

        public ListValue() 
        {
            values = new List<IValue>();
            if (Realm.Current.IsStandards) originalPrototype = Realm.Current.ArrayIntrinsicPrototype;
        }

        public ListValue(IEnumerable<IValue> values) : this()
        {
            this.values = values.ToList();
        }

        internal ListValue(ObjectValue properties, ObjectValue arrayPrototype)
        {
            namedProperties = properties;
            originalPrototype = arrayPrototype;
        }

        public IValue this[IValue key] 
        { 
            get
            {                
                if (IsExotic) return Get(key, this);
                key = PropertyAccess.IndexedKey(this, key);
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
                if (IsExotic)
                {
                    if (!TrySet(key, value, this)) throw WriteError(key);
                    return;
                }
                key = PropertyAccess.IndexedKey(this, key);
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
                if (IsExotic) return Get(new IntegerValue(index), this);
                if (HasIndex(index))
                    return values[index];

                IValue key = new StringValue(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Realm.Current.ArrayPrototype.Get(key, this);
            }

            set
            {
                if (IsExotic)
                {
                    IValue key = new IntegerValue(index);
                    if (!TrySet(key, value, this)) throw WriteError(key);
                    return;
                }
                if (index < 0) throw new ArgumentOutOfRangeException("index");
                CheckChange(adds: !HasIndex(index), removes: false, writes: true);
                if (index >= values.Count) Length = index + 1;
                values[index] = value;
            }
        }

        public IValue LengthValue
        {
            get
            {
                return new IntegerValue(IsExotic ? ArrayLength : Length);
            }

            set
            {
                if (IsExotic)
                {
                    if (!TrySet(lengthKey, value, this)) throw WriteError(lengthKey);
                }
                else
                {
                    if (value is not IntegerValue integerValue) throw new Exception("length must be an integer");
                    Length = (int)integerValue.Value;
                }
            }
        }

        public int Length
        {
            get
            {
                return IsExotic ? (int)Math.Min(ArrayLength, int.MaxValue) : values.Count;
            }

            set
            {
                if (value < 0) throw new Exception();
                if (IsExotic)
                {
                    LengthValue = new IntegerValue(value);
                    return;
                }
                CheckChange(adds: value > values.Count, removes: value < values.Count, writes: false);

                if (value < values.Count) values.RemoveRange(value, values.Count - value);
                else if (value > values.Count) values.AddRange(Enumerable.Repeat(
                    Realm.Current.IsStandards ? Hole : NullValue.Instance, value - values.Count));
            }
        }

        public bool Equals(IValue? other) => other == this;

        public override string ToString() =>
            ValueFormatter.FormatContainer(this, "[", "]", "[...]", values.Select(value => ReferenceEquals(value, Hole) ? "" : ValueFormatter.FormatNested(value)));

        private sealed class ArrayHole : IValue
        {
            public IValue this[IValue key] { get => UndefinedValue.Instance; set { } }
            public bool Equals(IValue? other) => ReferenceEquals(this, other);
            public override string ToString() => "";
        }
    }

    /// <summary>How far a list has been locked: see <see cref="ListValue.CheckChange"/>.</summary>
    internal enum ListIntegrity { None, NoExtensions, Sealed, Frozen }
}

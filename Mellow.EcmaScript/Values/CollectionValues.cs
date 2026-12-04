using System.Runtime.CompilerServices;
using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// Compares keys of a <see cref="MapValue"/> or <see cref="SetValue"/> as JavaScript does (SameValueZero): like
    /// <c>===</c>, so <c>1</c> and <c>1.0</c> are the same key and objects are only equal to themselves, except that
    /// <c>NaN</c> equals <c>NaN</c>. A character is the same key as the one-character string.
    /// </summary>
    internal sealed class KeyComparer : IEqualityComparer<IValue>
    {
        public static KeyComparer Instance { get; } = new KeyComparer();

        public bool Equals(IValue? x, IValue? y) => x is not null && y is not null && Operations.SameValueZero(x, y);

        public int GetHashCode(IValue value) => value switch
        {
            IntegerValue integer => HashNumber(integer.Value),
            NumberValue number => HashNumber(number.Value),
            StringValue text => text.Value.GetHashCode(),
            CharacterValue character => character.Value.ToString().GetHashCode(),
            BooleanValue boolean => boolean.Value ? 1 : 2,
            NullValue => 3,
            UndefinedValue => 4,
            BigIntValue big => big.Value.GetHashCode(),
            // Objects are equal only to themselves (or, for .NET objects, to wrappers of the same instance), which
            // their own hash codes already follow.
            _ => value.GetHashCode(),
        };

        /// <summary>A key as a Map or Set stores it: -0 becomes 0, as in JavaScript.</summary>
        public static IValue Normalise(IValue key) => key is NumberValue { Value: 0 } ? new IntegerValue(0) : key;

        // Integers and numbers with the same value must hash alike, as must 0 and -0; NaN hashes to one value.
        private static int HashNumber(double value) => double.IsNaN(value) ? 5 : value == 0 ? 0 : value.GetHashCode();
    }

    internal sealed class CollectionIteration
    {
        private readonly Dictionary<IValue, long> order = new(KeyComparer.Instance);
        private readonly SortedList<long, IValue> positions = [];
        private long lastPosition;

        public CollectionIteration(IEnumerable<IValue> keys)
        {
            foreach (IValue value in keys) Add(value);
        }

        public void Add(IValue value)
        {
            if (order.TryAdd(value, lastPosition + 1)) positions.Add(++lastPosition, value);
        }

        public void Remove(IValue value)
        {
            if (order.Remove(value, out long position)) positions.Remove(position);
        }

        public void Clear()
        {
            order.Clear();
            positions.Clear();
        }

        public IEnumerable<IValue> Enumerate()
        {
            long previous = 0;
            while (true)
            {
                int low = 0;
                int high = positions.Count;
                while (low < high)
                {
                    int middle = low + (high - low) / 2;
                    if (positions.Keys[middle] <= previous) low = middle + 1;
                    else high = middle;
                }
                if (low == positions.Count) yield break;
                previous = positions.Keys[low];
                yield return positions.Values[low];
            }
        }
    }

    /// <summary>
    /// A JavaScript-style <c>Map</c>: entries keyed by any value, kept in the order they were added. Created by
    /// <c>Map()</c>; its methods are in <see cref="Builtins.CollectionMethods"/>.
    /// </summary>
    public class MapValue : IIterable
    {
        private CollectionIteration? iteration;

        public MapValue() { }

        internal MapValue(IValue prototype) => OwnPropertyStore = new ObjectValue(prototype);

        internal ObjectValue? OwnPropertyStore { get; }

        /// <summary>The <c>[key, value]</c> pairs in insertion order.</summary>
        public IEnumerable<IValue> Iterate() => IterationEntries().Select(entry => (IValue)new ListValue(new[] { entry.Key, entry.Value }));

        internal IEnumerable<KeyValuePair<IValue, IValue>> IterationEntries() => Realm.Current.IsStandards
            ? LiveEntries() : Entries.ToArray();

        private IEnumerable<KeyValuePair<IValue, IValue>> LiveEntries()
        {
            iteration ??= new CollectionIteration(Entries.Keys);
            foreach (IValue key in iteration.Enumerate())
                if (Entries.TryGetValue(key, out IValue? value)) yield return new(key, value);
        }

        internal void Set(IValue key, IValue value)
        {
            key = KeyComparer.Normalise(key);
            Entries[key] = value;
            iteration?.Add(key);
        }

        internal bool Remove(IValue key)
        {
            if (!Entries.Remove(key)) return false;
            iteration?.Remove(key);
            return true;
        }

        internal void Clear()
        {
            Entries.Clear();
            iteration?.Clear();
        }

        public MapValue(IEnumerable<KeyValuePair<IValue, IValue>> entries)
        {
            foreach (KeyValuePair<IValue, IValue> entry in entries) Entries[KeyComparer.Normalise(entry.Key)] = entry.Value;
        }

        /// <summary>The entries, in the order they were added. Setting an existing key keeps its position.</summary>
        public OrderedDictionary<IValue, IValue> Entries { get; } = new OrderedDictionary<IValue, IValue>(KeyComparer.Instance);

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this)
                : key == SymbolValue.Iterator ? Realm.Current.IsStandards ? Builtins.CollectionMethods.GetMapMethod("entries") : Iteration.IteratorMethod
                : key is StringValue { Value: "size" }
                ? new IntegerValue(Entries.Count)
                : key is StringValue name ? Builtins.CollectionMethods.GetMapMethod(name.Value) : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore is null) throw new Exception("Use map.set(key, value) to add entries to a Map");
                if (!OwnPropertyStore.TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot assign a Map property"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);

        /// <summary>As JavaScript consoles show it: <c>Map(2) {"a" => 1, "b" => 2}</c>.</summary>
        public override string ToString() =>
            ValueFormatter.FormatContainer(this, $"Map({Entries.Count}) {{", "}", "Map {...}",
                Entries.Select(entry => $"{ValueFormatter.FormatNested(entry.Key)} => {ValueFormatter.FormatNested(entry.Value)}"));
    }

    /// <summary>
    /// A JavaScript-style <c>Set</c>: distinct values, kept in the order they were added. Created by <c>Set()</c>; its
    /// methods are in <see cref="Builtins.CollectionMethods"/>.
    /// </summary>
    public class SetValue : IIterable
    {
        private CollectionIteration? iteration;

        public SetValue() { }

        internal SetValue(IValue prototype) => OwnPropertyStore = new ObjectValue(prototype);

        internal ObjectValue? OwnPropertyStore { get; }

        /// <summary>The values in insertion order.</summary>
        public IEnumerable<IValue> Iterate() => Realm.Current.IsStandards
            ? (iteration ??= new CollectionIteration(items.Keys)).Enumerate() : items.Keys.ToArray();

        public SetValue(IEnumerable<IValue> items)
        {
            foreach (IValue item in items) Add(item);
        }

        // An ordered dictionary of value to itself, for insertion order with JavaScript's key equality.
        private readonly OrderedDictionary<IValue, IValue> items = new OrderedDictionary<IValue, IValue>(KeyComparer.Instance);

        /// <summary>The values, in the order they were added.</summary>
        public IEnumerable<IValue> Items => items.Keys;
        public int Count => items.Count;

        /// <summary>Adds a value unless an equal one is already there (which keeps its position).</summary>
        public void Add(IValue value)
        {
            value = KeyComparer.Normalise(value);
            if (items.TryAdd(value, value)) iteration?.Add(value);
        }
        public bool Contains(IValue value) => items.ContainsKey(value);
        public bool Remove(IValue value)
        {
            if (!items.Remove(value)) return false;
            iteration?.Remove(value);
            return true;
        }
        public void Clear()
        {
            items.Clear();
            iteration?.Clear();
        }

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this)
                : key == SymbolValue.Iterator ? Realm.Current.IsStandards ? Builtins.CollectionMethods.GetSetMethod("values") : Iteration.IteratorMethod
                : key is StringValue { Value: "size" }
                ? new IntegerValue(items.Count)
                : key is StringValue name ? Builtins.CollectionMethods.GetSetMethod(name.Value) : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore is null) throw new Exception("Use set.add(value) to add values to a Set");
                if (!OwnPropertyStore.TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot assign a Set property"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);

        /// <summary>As JavaScript consoles show it: <c>Set(2) {1, 2}</c>.</summary>
        public override string ToString() =>
            ValueFormatter.FormatContainer(this, $"Set({items.Count}) {{", "}", "Set {...}", items.Keys.Select(ValueFormatter.FormatNested));
    }
}

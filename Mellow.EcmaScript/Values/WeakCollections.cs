using System.Runtime.CompilerServices;
using Mellow.EcmaScript.Builtins;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A WeakMap: like a Map, but its keys must be objects (objects, lists, functions and so on, or symbols that weren't
    /// made by <c>Symbol.for</c>), and holding one as a key doesn't keep it alive. When nothing else refers to a key,
    /// its entry goes. So, as in JavaScript, there's no <c>size</c>, and the entries can't be listed.
    /// </summary>
    public sealed class WeakMapValue : IValue
    {
        // The entries are held by the keys (see WeakEntries).
        private readonly WeakCollectionToken token = new();

        public WeakMapValue() { }

        ~WeakMapValue() => token.MarkDead();

        internal WeakMapValue(IValue prototype) => OwnPropertyStore = new ObjectValue(prototype);

        internal ObjectValue? OwnPropertyStore { get; }

        internal IValue Get(IValue key) =>
            WeakCollections.CanBeKey(key) && WeakEntries.Find(key) is { } entries && entries.TryGet(token, out IValue value) ? value : UndefinedValue.Instance;
        internal bool Has(IValue key) => WeakCollections.CanBeKey(key) && WeakEntries.Find(key) is { } entries && entries.TryGet(token, out _);
        internal void Set(IValue key, IValue value) => WeakEntries.For(WeakCollections.CheckKey(key, "weak map")).Set(token, value);
        internal bool Delete(IValue key) => WeakCollections.CanBeKey(key) && WeakEntries.Find(key) is { } entries && entries.Remove(token);

        internal IValue GetOrInsert(IValue key, IValue value, IFunction? compute)
        {
            if (WeakEntries.Find(key) is { } entries && entries.TryGet(token, out IValue existing)) return existing;
            if (compute is not null) value = compute.Call(UndefinedValue.Instance, [key]);
            WeakEntries.For(key).Set(token, value);
            return value;
        }

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this) :
                key is StringValue name ? WeakCollections.MapMethod(name.Value) : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore is null) throw new Exception("Use weakMap.set(key, value) to add entries to a WeakMap");
                if (!OwnPropertyStore.TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot assign a WeakMap property"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "WeakMap {<items unknown>}";
    }

    /// <summary>A WeakSet: a set of objects that doesn't keep them alive (see <see cref="WeakMapValue"/>).</summary>
    public sealed class WeakSetValue : IValue
    {
        // The entries are held by the values (see WeakEntries).
        private readonly WeakCollectionToken token = new();

        public WeakSetValue() { }

        ~WeakSetValue() => token.MarkDead();

        internal WeakSetValue(IValue prototype) => OwnPropertyStore = new ObjectValue(prototype);

        internal ObjectValue? OwnPropertyStore { get; }

        internal bool Has(IValue value) => WeakCollections.CanBeKey(value) && WeakEntries.Find(value) is { } entries && entries.TryGet(token, out _);
        internal void Add(IValue value) => WeakEntries.For(WeakCollections.CheckKey(value, "weak set")).Set(token, BooleanValue.True);
        internal bool Delete(IValue value) => WeakCollections.CanBeKey(value) && WeakEntries.Find(value) is { } entries && entries.Remove(token);

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this) :
                key is StringValue name ? WeakCollections.SetMethod(name.Value) : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore is null) throw new Exception("Use weakSet.add(value) to add values to a WeakSet");
                if (!OwnPropertyStore.TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot assign a WeakSet property"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "WeakSet {<items unknown>}";
    }

    /// <summary>The <c>WeakMap</c> and <c>WeakSet</c> constructors and methods.</summary>
    internal static class WeakCollections
    {
        /// <summary>Whether a value can be a weak key: anything with an identity, as in JavaScript.</summary>
        public static bool CanBeKey(IValue value) =>
            PropertyAccess.IsObject(value) || value is SymbolValue { RegistryKey: null };

        public static IValue CheckKey(IValue value, string kind) => CanBeKey(value)
            ? value
            : throw new ScriptException(new ErrorValue("TypeError", $"Invalid value used in {kind}: {ValueFormatter.FormatNested(value)}"));

        /// <summary><c>new WeakMap(entries?)</c>, from any iterable of [key, value] pairs.</summary>
        public static NativeFunction WeakMapConstructor { get; } = new NativeFunction("WeakMap", (thisValue, args) =>
        {
            WeakMapValue map = new WeakMapValue();
            IValue source = Arguments.Get(args, 0);
            if (!Operators.Operations.IsNullish(source))
                foreach (IValue entry in Iteration.Values(source, ValueFormatter.FormatNested(source), "used to fill a WeakMap"))
                    map.Set(entry[new IntegerValue(0)], entry[new IntegerValue(1)]);
            return map;
        }) { InstanceTest = value => value is WeakMapValue };

        /// <summary><c>new WeakSet(values?)</c>, from any iterable.</summary>
        public static NativeFunction WeakSetConstructor { get; } = new NativeFunction("WeakSet", (thisValue, args) =>
        {
            WeakSetValue set = new WeakSetValue();
            IValue source = Arguments.Get(args, 0);
            if (!Operators.Operations.IsNullish(source))
                foreach (IValue item in Iteration.Values(source, ValueFormatter.FormatNested(source), "used to fill a WeakSet")) set.Add(item);
            return set;
        }) { InstanceTest = value => value is WeakSetValue };

        private static readonly Dictionary<string, NativeFunction> mapMethods = new[]
        {
            Map("get", (map, args) => map.Get(Arguments.Get(args, 0))),
            Map("set", (map, args) => { map.Set(Arguments.Get(args, 0), Arguments.Get(args, 1)); return map; }),
            Map("has", (map, args) => BooleanValue.From(map.Has(Arguments.Get(args, 0)))),
            Map("delete", (map, args) => BooleanValue.From(map.Delete(Arguments.Get(args, 0)))),
        }.ToDictionary(method => method.Name);

        private static readonly Dictionary<string, NativeFunction> setMethods = new[]
        {
            Set("add", (set, args) => { set.Add(Arguments.Get(args, 0)); return set; }),
            Set("has", (set, args) => BooleanValue.From(set.Has(Arguments.Get(args, 0)))),
            Set("delete", (set, args) => BooleanValue.From(set.Delete(Arguments.Get(args, 0)))),
        }.ToDictionary(method => method.Name);

        public static IValue MapMethod(string name) => mapMethods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;
        public static IValue SetMethod(string name) => setMethods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        internal static IEnumerable<NativeFunction> StandardMapMethods => mapMethods.Values.Concat(new[]
        {
            Map("getOrInsert", (map, args) => map.GetOrInsert(CheckKey(Arguments.Get(args, 0), "weak map"), Arguments.Get(args, 1), null)),
            Map("getOrInsertComputed", (map, args) => map.GetOrInsert(CheckKey(Arguments.Get(args, 0), "weak map"),
                UndefinedValue.Instance, Arguments.Function(args, 1, "getOrInsertComputed"))),
        });

        internal static IEnumerable<NativeFunction> SetMethods => setMethods.Values;

        private static NativeFunction Map(string name, Func<WeakMapValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(
                thisValue as WeakMapValue ?? throw new ScriptException(new ErrorValue("TypeError", $"{name} called on something that isn't a WeakMap")), args))
            { Arity = name is "set" or "getOrInsert" or "getOrInsertComputed" ? 2 : 1 };

        private static NativeFunction Set(string name, Func<WeakSetValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(
                thisValue as WeakSetValue ?? throw new ScriptException(new ErrorValue("TypeError", $"{name} called on something that isn't a WeakSet")), args))
            { Arity = 1 };
    }
}

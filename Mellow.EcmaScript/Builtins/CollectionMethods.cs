using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// The <c>Map</c> and <c>Set</c> globals and their methods, following JavaScript. <c>keys()</c>, <c>values()</c> and
    /// <c>entries()</c> return lists rather than iterators, since the language has no iterators.
    /// </summary>
    public static partial class CollectionMethods
    {
        #region Map

        private static readonly Dictionary<string, NativeFunction> mapMethods = new[]
        {
            MapMethod("get", (map, args) => map.Entries.TryGetValue(Arguments.Get(args, 0), out IValue? value) ? value : UndefinedValue.Instance),
            MapMethod("set", (map, args) =>
            {
                map.Set(Arguments.Get(args, 0), Arguments.Get(args, 1));
                return map;
            }),
            MapMethod("has", (map, args) => BooleanValue.From(map.Entries.ContainsKey(Arguments.Get(args, 0)))),
            MapMethod("delete", (map, args) => BooleanValue.From(map.Remove(Arguments.Get(args, 0)))),
            MapMethod("clear", (map, args) =>
            {
                map.Clear();
                return UndefinedValue.Instance;
            }),
            MapMethod("keys", (map, args) => new IteratorValue(map.IterationEntries().Select(entry => entry.Key), IteratorKind.Map)),
            MapMethod("values", (map, args) => new IteratorValue(map.IterationEntries().Select(entry => entry.Value), IteratorKind.Map)),
            MapMethod("entries", (map, args) => new IteratorValue(map.IterationEntries().Select(Pair), IteratorKind.Map)),
            // The callback receives (value, key, map), over a snapshot of the entries.
            MapMethod("forEach", (map, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "forEach");
                foreach (KeyValuePair<IValue, IValue> entry in map.IterationEntries())
                    callback.Call(UndefinedValue.Instance, new[] { entry.Value, entry.Key, map });
                return UndefinedValue.Instance;
            }),
        }.ToDictionary(method => method.Name);

        /// <summary>The built-in Map method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue GetMapMethod(string name) => mapMethods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> MapMethodNames => mapMethods.Keys;

        /// <summary>
        /// <c>Map()</c>, or <c>Map(entries)</c> from a list of <c>[key, value]</c> pairs, another Map (a copy) or an
        /// object (its properties). It can be called with or without <c>new</c>.
        /// </summary>
        internal static NativeFunction MapConstructor { get; } = new NativeFunction("Map", (thisValue, args) => Arguments.Get(args, 0) switch
        {
            UndefinedValue or NullValue => new MapValue(),
            MapValue other => new MapValue(other.Entries),
            ObjectValue obj => new MapValue(obj.OwnProperties),
            // Any other iterable of [key, value] pairs, such as a list or a Set.
            IIterable pairs and not StringValue and not CharacterValue => new MapValue(pairs.Iterate().Select(ToEntry)),
            IValue other when Iteration.IsIterable(other) => new MapValue(Iteration.Values(other, other).Select(ToEntry)),
            IValue other => throw new Exception($"Map expects a list of [key, value] pairs, not {other}"),
        }, MapStatics()) { InstanceTest = value => value is MapValue };

        private static KeyValuePair<IValue, IValue> ToEntry(IValue item) => item is ListValue pair && pair.Items.Count >= 1
            ? new KeyValuePair<IValue, IValue>(pair.Items[0], pair.Items.Count > 1 ? pair.Items[1] : UndefinedValue.Instance)
            : throw new Exception("Map expects a list of [key, value] pairs");

        private static IValue Pair(KeyValuePair<IValue, IValue> entry) => new ListValue(new[] { entry.Key, entry.Value });

        private static NativeFunction MapMethod(string name, Func<MapValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation(thisValue as MapValue ?? throw new Exception($"{name} called on something that isn't a Map"), args));

        #endregion

        #region Set

        private static readonly Dictionary<string, NativeFunction> setMethods = new[]
        {
            SetMethod("add", (set, args) =>
            {
                set.Add(Arguments.Get(args, 0));
                return set;
            }),
            SetMethod("has", (set, args) => BooleanValue.From(set.Contains(Arguments.Get(args, 0)))),
            SetMethod("delete", (set, args) => BooleanValue.From(set.Remove(Arguments.Get(args, 0)))),
            SetMethod("clear", (set, args) =>
            {
                set.Clear();
                return UndefinedValue.Instance;
            }),
            SetMethod("values", (set, args) => new IteratorValue(set.Iterate(), IteratorKind.Set)),
            // As in JavaScript, a Set's keys are its values, and its entries are [value, value] pairs.
            SetMethod("keys", (set, args) => new IteratorValue(set.Iterate(), IteratorKind.Set)),
            SetMethod("entries", (set, args) => new IteratorValue(set.Iterate().Select(item => (IValue)new ListValue(new[] { item, item })), IteratorKind.Set)),
            // The callback receives (value, value, set).
            SetMethod("forEach", (set, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "forEach");
                foreach (IValue item in set.Iterate())
                    callback.Call(UndefinedValue.Instance, new[] { item, item, set });
                return UndefinedValue.Instance;
            }),
        }.Concat(AddedSetMethods()).ToDictionary(method => method.Name);

        /// <summary>The built-in Set method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue GetSetMethod(string name) => setMethods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> SetMethodNames => setMethods.Keys;

        /// <summary>
        /// <c>Set()</c>, or <c>Set(items)</c> from anything iterable: a list, another Set (a copy), a Map (its [key, value]
        /// pairs) or text (its characters, as one-character strings). Duplicates are dropped.
        /// </summary>
        internal static NativeFunction SetConstructor { get; } = new NativeFunction("Set", (thisValue, args) => Arguments.Get(args, 0) switch
        {
            UndefinedValue or NullValue => new SetValue(),
            IIterable items => new SetValue(items.Iterate()),
            IValue other when Iteration.IsIterable(other) => new SetValue(Iteration.Values(other, other)),
            IValue other => throw new Exception($"Set expects a list, not {other}"),
        }) { InstanceTest = value => value is SetValue };

        private static NativeFunction SetMethod(string name, Func<SetValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation(thisValue as SetValue ?? throw new Exception($"{name} called on something that isn't a Set"), args));

        #endregion
    }
}

using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed class StandardsCollections
{
    private static readonly StringValue zero = new("0");
    private static readonly StringValue one = new("1");
    private readonly ObjectValue mapPrototype;
    private readonly ObjectValue setPrototype;
    private readonly ObjectValue weakMapPrototype;
    private readonly ObjectValue weakSetPrototype;
    private readonly ObjectValue weakRefPrototype;
    private readonly ObjectValue finalizationRegistryPrototype;

    internal StandardsCollections(Realm realm)
    {
        mapPrototype = new ObjectValue(realm.ObjectPrototype);
        setPrototype = new ObjectValue(realm.ObjectPrototype);
        weakMapPrototype = new ObjectValue(realm.ObjectPrototype);
        weakSetPrototype = new ObjectValue(realm.ObjectPrototype);
        weakRefPrototype = new ObjectValue(realm.ObjectPrototype);
        finalizationRegistryPrototype = new ObjectValue(realm.ObjectPrototype);
        MapConstructor = new Constructor("Map", realm, mapPrototype, (args, target) =>
        {
            MapValue map = new(PrototypeFrom(target, collections => collections.mapPrototype));
            AddEntries(map, Arguments.Get(args, 0), "set", pairs: true);
            return map;
        });
        SetConstructor = new Constructor("Set", realm, setPrototype, (args, target) =>
        {
            SetValue set = new(PrototypeFrom(target, collections => collections.setPrototype));
            AddEntries(set, Arguments.Get(args, 0), "add", pairs: false);
            return set;
        });
        WeakMapConstructor = new Constructor("WeakMap", realm, weakMapPrototype, (args, target) =>
        {
            WeakMapValue map = new(PrototypeFrom(target, collections => collections.weakMapPrototype));
            AddEntries(map, Arguments.Get(args, 0), "set", pairs: true);
            return map;
        });
        WeakSetConstructor = new Constructor("WeakSet", realm, weakSetPrototype, (args, target) =>
        {
            WeakSetValue set = new(PrototypeFrom(target, collections => collections.weakSetPrototype));
            AddEntries(set, Arguments.Get(args, 0), "add", pairs: false);
            return set;
        });
        WeakRefConstructor = new Constructor("WeakRef", realm, weakRefPrototype, (args, target) =>
        {
            IValue value = WeakCollections.CheckKey(Arguments.Get(args, 0), "WeakRef");
            IValue prototype = PrototypeFrom(target, collections => collections.weakRefPrototype);
            EventLoop.Current.KeepObject(value);
            return new WeakRefValue(value, prototype);
        }) { Arity = 1 };
        FinalizationRegistryConstructor = new Constructor("FinalizationRegistry", realm, finalizationRegistryPrototype, (args, target) =>
        {
            IFunction callback = Arguments.Function(args, 0, "FinalizationRegistry");
            return new FinalizationRegistryValue(callback, PrototypeFrom(target, collections => collections.finalizationRegistryPrototype));
        }) { Arity = 1 };

        InitializePrototype(MapConstructor, mapPrototype, receiver => CollectionMethods.RequireMap(receiver).Entries.Count);
        foreach (string name in CollectionMethods.MapMethodNames)
            Define(mapPrototype, (NativeFunction)CollectionMethods.GetMapMethod(name));
        Define(mapPrototype, CollectionMethods.MapMethod("getOrInsert", (map, args) =>
            GetOrInsert(map, Arguments.Get(args, 0), Arguments.Get(args, 1), null)));
        Define(mapPrototype, CollectionMethods.MapMethod("getOrInsertComputed", (map, args) =>
            GetOrInsert(map, Arguments.Get(args, 0), UndefinedValue.Instance, Arguments.Function(args, 1, "getOrInsertComputed"))));
        mapPrototype.DefineOwn(SymbolValue.Iterator, mapPrototype[new StringValue("entries")], enumerable: false);
        Define(realm.NativeProperties(MapConstructor), new NativeFunction("groupBy", (_, args) =>
        {
            MapValue map = new(mapPrototype);
            foreach ((IValue key, IValue item) in Globals.Group(args, "Map.groupBy"))
            {
                if (!map.Entries.TryGetValue(key, out IValue? group))
                    map.Set(key, group = new ListValue());
                ((ListValue)group).Items.Add(item);
            }
            return map;
        }) { Arity = 2 });

        InitializePrototype(SetConstructor, setPrototype, receiver => CollectionMethods.RequireSet(receiver).Count);
        foreach (string name in new[] { "add", "has", "delete", "clear", "values", "entries", "forEach" })
            Define(setPrototype, (NativeFunction)CollectionMethods.GetSetMethod(name));
        IValue values = setPrototype[new StringValue("values")];
        setPrototype.DefineOwn(new StringValue("keys"), values, enumerable: false);
        setPrototype.DefineOwn(SymbolValue.Iterator, values, enumerable: false);
        foreach (NativeFunction method in SetOperations()) Define(setPrototype, method);

        InitializePrototype(WeakMapConstructor, weakMapPrototype);
        foreach (NativeFunction method in WeakCollections.StandardMapMethods) Define(weakMapPrototype, method);
        InitializePrototype(WeakSetConstructor, weakSetPrototype);
        foreach (NativeFunction method in WeakCollections.SetMethods) Define(weakSetPrototype, method);
        InitializePrototype(WeakRefConstructor, weakRefPrototype);
        Define(weakRefPrototype, WeakRefValue.DerefMethod);
        InitializePrototype(FinalizationRegistryConstructor, finalizationRegistryPrototype);
        Define(finalizationRegistryPrototype, FinalizationRegistryValue.RegisterMethod);
        Define(finalizationRegistryPrototype, FinalizationRegistryValue.UnregisterMethod);

        void Define(ObjectValue target, NativeFunction method) =>
            target.DefineOwn(new StringValue(method.Name), method.InRealm(realm), enumerable: false);

        void InitializePrototype(NativeFunction constructor, ObjectValue prototype, Func<IValue, int>? size = null)
        {
            prototype.DefineOwn(new StringValue("constructor"), constructor, enumerable: false);
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue(constructor.Name), false, false, true);
            if (size is null) return;
            NativeFunction getter = new("get size", (receiver, _) => new IntegerValue(size(receiver)));
            prototype.DefineAccessor(new StringValue("size"), getter.InRealm(realm), null, enumerable: false);
            NativeFunction species = new("get [Symbol.species]", (receiver, _) => receiver);
            realm.NativeProperties(constructor).DefineAccessor(SymbolValue.Species, species.InRealm(realm), null, enumerable: false);
        }
    }

    internal NativeFunction MapConstructor { get; }
    internal NativeFunction SetConstructor { get; }
    internal NativeFunction WeakMapConstructor { get; }
    internal NativeFunction WeakSetConstructor { get; }
    internal NativeFunction WeakRefConstructor { get; }
    internal NativeFunction FinalizationRegistryConstructor { get; }

    private static IValue PrototypeFrom(IFunction target, Func<StandardsCollections, ObjectValue> intrinsic)
    {
        IValue prototype = PropertyAccess.Get(target, new StringValue("prototype"), target);
        return PropertyAccess.IsObject(prototype) ? prototype : intrinsic(CallOperations.RealmOf(target).Collections);
    }

    internal static void AddEntries(IValue collection, IValue iterable, string method, bool pairs)
    {
        if (Operations.IsNullish(iterable)) return;
        if (PropertyAccess.Get(collection, new StringValue(method), collection) is not IFunction add)
            throw EnvironmentRecord.Error("TypeError", $"The collection's {method} method is not callable");
        AddEntriesFromIterable(collection, iterable, add, pairs);
    }

    internal static void AddEntriesFromIterable(IValue collection, IValue iterable, IFunction add, bool pairs)
    {
        IteratorRecord iterator = IteratorRecord.Open(iterable);
        while (iterator.TryStep(out IValue item))
        {
            ScriptException? thrown = null;
            try
            {
                if (pairs)
                {
                    IteratorRecord.RequireObject(item);
                    IValue key = PropertyAccess.Get(item, zero, item);
                    IValue value = PropertyAccess.Get(item, one, item);
                    add.Call(collection, [key, value]);
                }
                else add.Call(collection, [item]);
            }
            catch (ScriptException error) { thrown = error; }
            if (thrown is not null) throw iterator.CloseAndRethrow(thrown);
        }
    }

    private static IValue GetOrInsert(MapValue map, IValue key, IValue value, IFunction? callback)
    {
        key = KeyComparer.Normalise(key);
        if (map.Entries.TryGetValue(key, out IValue? existing)) return existing;
        if (callback is not null) value = callback.Call(UndefinedValue.Instance, [key]);
        map.Set(key, value);
        return value;
    }

    private IEnumerable<NativeFunction> SetOperations()
    {
        yield return Method("union", (set, other) =>
        {
            IteratorRecord keys = other.OpenKeys();
            SetValue result = Copy(set);
            while (keys.TryStep(out IValue item)) result.Add(item);
            return result;
        });
        yield return Method("intersection", (set, other) =>
        {
            SetValue result = new(setPrototype);
            if (set.Count <= other.Size)
            {
                foreach (IValue item in set.Iterate())
                    if (other.Contains(item)) result.Add(item);
            }
            else
            {
                IteratorRecord keys = other.OpenKeys();
                while (keys.TryStep(out IValue item))
                    if (set.Contains(item)) result.Add(item);
            }
            return result;
        });
        yield return Method("difference", (set, other) =>
        {
            SetValue result = Copy(set);
            if (set.Count <= other.Size)
            {
                foreach (IValue item in result.Iterate())
                    if (other.Contains(item)) result.Remove(item);
            }
            else
            {
                IteratorRecord keys = other.OpenKeys();
                while (keys.TryStep(out IValue item)) result.Remove(item);
            }
            return result;
        });
        yield return Method("symmetricDifference", (set, other) =>
        {
            IteratorRecord keys = other.OpenKeys();
            SetValue result = Copy(set);
            while (keys.TryStep(out IValue item))
            {
                if (set.Contains(item)) result.Remove(item);
                else result.Add(item);
            }
            return result;
        });
        yield return Method("isSubsetOf", (set, other) =>
            BooleanValue.From(set.Count <= other.Size && set.Iterate().All(other.Contains)));
        yield return Method("isSupersetOf", (set, other) =>
            BooleanValue.From(set.Count >= other.Size && TestKeys(other, set.Contains, expected: true)));
        yield return Method("isDisjointFrom", (set, other) =>
            BooleanValue.From(set.Count <= other.Size
                ? !set.Iterate().Any(other.Contains)
                : TestKeys(other, set.Contains, expected: false)));

        SetValue Copy(SetValue set)
        {
            SetValue copy = new(setPrototype);
            foreach (IValue value in set.Items) copy.Add(value);
            return copy;
        }

        static NativeFunction Method(string name, Func<SetValue, SetRecord, IValue> invoke) =>
            CollectionMethods.SetMethod(name, (set, args) => invoke(set, SetRecord.Read(Arguments.Get(args, 0))));
    }

    private static bool TestKeys(SetRecord other, Func<IValue, bool> test, bool expected)
    {
        IteratorRecord keys = other.OpenKeys();
        while (keys.TryStep(out IValue item))
        {
            if (test(item) == expected) continue;
            keys.Close();
            return false;
        }
        return true;
    }

    private sealed record SetRecord(IValue Receiver, double Size, IFunction Has, IFunction Keys)
    {
        public bool Contains(IValue value) => Has.Call(Receiver, [value]).AsBool();
        public IteratorRecord OpenKeys() => IteratorRecord.FromMethod(Receiver, Keys);

        internal static SetRecord Read(IValue value)
        {
            if (!PropertyAccess.IsObject(value))
                throw EnvironmentRecord.Error("TypeError", "Expected a set-like object");
            double rawSize = Operations.ToArithmetic(PropertyAccess.Get(value, new StringValue("size"), value)).AsDouble();
            if (double.IsNaN(rawSize)) throw EnvironmentRecord.Error("TypeError", "The set size is NaN");
            double size = Math.Truncate(rawSize);
            if (size < 0) throw EnvironmentRecord.Error("RangeError", "The set size is negative");
            if (PropertyAccess.Get(value, new StringValue("has"), value) is not IFunction has)
                throw EnvironmentRecord.Error("TypeError", "The set's has method is not callable");
            if (PropertyAccess.Get(value, new StringValue("keys"), value) is not IFunction keys)
                throw EnvironmentRecord.Error("TypeError", "The set's keys method is not callable");
            return new SetRecord(value, size, has, keys);
        }
    }

    private sealed class Constructor : NativeFunction, IConstructor
    {
        private readonly Func<IReadOnlyList<IValue>, IFunction, IValue> construct;

        internal Constructor(string name, Realm realm, ObjectValue prototype,
            Func<IReadOnlyList<IValue>, IFunction, IValue> construct)
            : base(name, (_, _) =>
            {
                using IDisposable scope = realm.Enter();
                throw EnvironmentRecord.Error("TypeError", $"{name} must be called with new");
            })
        {
            FunctionRealm = realm;
            PrototypeObject = () => prototype;
            this.construct = construct;
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            using IDisposable scope = FunctionRealm!.Enter();
            return construct(arguments, newTarget);
        }
    }
}

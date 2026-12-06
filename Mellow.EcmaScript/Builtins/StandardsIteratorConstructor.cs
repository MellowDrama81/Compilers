using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed class StandardsIteratorConstructor : NativeFunction, IConstructor
{
    private static readonly StringValue prototypeKey = new("prototype");
    private readonly Realm realm;
    private enum Operation { Map, Filter, Take, Drop, FlatMap, Reduce, ToArray, ForEach, Some, Every, Find }

    public StandardsIteratorConstructor(Realm realm) : base("Iterator", (_, _) =>
        throw EnvironmentRecord.Error("TypeError", "Iterator cannot be called directly"), StaticMethods(realm))
    {
        this.realm = realm;
        FunctionRealm = realm;
        PrototypeObject = () => realm.IteratorPrototype;
        InitializePrototypes();
    }

    public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
    {
        using IDisposable scope = realm.Enter();
        if (ReferenceEquals(this, newTarget)) throw EnvironmentRecord.Error("TypeError", "Iterator must be subclassed");
        IValue prototype = newTarget[prototypeKey];
        return new ObjectValue(PropertyAccess.IsObject(prototype) ? prototype : CallOperations.RealmOf(newTarget).IteratorPrototype);
    }

    private static IEnumerable<KeyValuePair<string, IValue>> StaticMethods(Realm realm)
    {
        yield return new("from", Method(realm, "from", 1, (_, args) => From(realm, Arguments.Get(args, 0))));
        yield return new("concat", Method(realm, "concat", 0, (_, args) => Concat(realm, args)));
    }

    private void InitializePrototypes()
    {
        ObjectValue prototype = realm.IteratorPrototype;
        DefineOverride(new StringValue("constructor"), "constructor", this);
        DefineOverride(SymbolValue.ToStringTag, "[Symbol.toStringTag]", new StringValue("Iterator"));
        prototype.DefineDataProperty(SymbolValue.Iterator,
            Method(realm, "[Symbol.iterator]", 0, (receiver, _) => receiver), true, false, true);

        foreach (Operation mode in Enum.GetValues<Operation>())
        {
            string name = mode.ToString();
            name = char.ToLowerInvariant(name[0]) + name[1..];
            DefineMethod(prototype, name, mode == Operation.ToArray ? 0 : 1, (receiver, args) => Run(mode, receiver, args));
        }

        DefineMethod(realm.WrappedIteratorPrototype, "next", 0, (receiver, _) =>
            Require<WrappedIterator>(receiver).Iterator.Invoke(ResumeKind.Next, [])!);
        DefineMethod(realm.WrappedIteratorPrototype, "return", 0, (receiver, _) =>
            Require<WrappedIterator>(receiver).Iterator.Invoke(ResumeKind.Return, []) ?? GeneratorValue.Result(UndefinedValue.Instance, true));
        DefineMethod(realm.IteratorHelperPrototype, "next", 0, (receiver, _) => Require<Helper>(receiver).Next());
        DefineMethod(realm.IteratorHelperPrototype, "return", 0, (receiver, _) => Require<Helper>(receiver).Return());
        realm.IteratorHelperPrototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("Iterator Helper"), false, false, true);
        return;

        void DefineOverride(IValue key, string name, IValue value)
        {
            prototype.DefineAccessor(key, Method(realm, $"get {name}", 0, (_, _) => value),
                Method(realm, $"set {name}", 1, (receiver, args) =>
                {
                    if (!PropertyAccess.IsObject(receiver) || ReferenceEquals(receiver, prototype))
                        throw EnvironmentRecord.Error("TypeError", "Invalid iterator property receiver");
                    IValue replacement = Arguments.Get(args, 0);
                    if (ObjectOperations.GetOwnDescriptor(receiver, key) is null)
                        ObjectOperations.Define(receiver, key, new PropertyDescriptor(true, true, replacement, true));
                    else if (!ObjectOperations.Set(receiver, key, replacement, receiver))
                        throw EnvironmentRecord.Error("TypeError", "Cannot set the iterator property");
                    return UndefinedValue.Instance;
                }), enumerable: false);
        }
    }

    private void DefineMethod(ObjectValue prototype, string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> body) =>
        prototype.DefineDataProperty(new StringValue(name), Method(realm, name, arity, body), true, false, true);

    private static NativeFunction Method(Realm realm, string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> body) =>
        new(name, (receiver, args) =>
        {
            using IDisposable scope = realm.Enter();
            return body(receiver, args);
        }) { Arity = arity, FunctionRealm = realm };

    private static T Require<T>(IValue value) where T : ObjectValue =>
        value as T ?? throw EnvironmentRecord.Error("TypeError", "The iterator method has an incompatible receiver");

    private static IValue From(Realm realm, IValue value)
    {
        IteratorRecord record = IteratorRecord.Flatten(value, allowString: true);
        for (IValue proto = PropertyAccess.PrototypeOf(record.Iterator); PropertyAccess.IsObject(proto); proto = PropertyAccess.PrototypeOf(proto))
            if (ReferenceEquals(proto, realm.IteratorPrototype)) return record.Iterator;
        return new WrappedIterator(realm.WrappedIteratorPrototype, record);
    }

    private static IValue Concat(Realm realm, IReadOnlyList<IValue> args)
    {
        (IValue Value, IFunction Method)[] sources = args.Select(value =>
        {
            if (!PropertyAccess.IsObject(value) || PropertyAccess.Get(value, SymbolValue.Iterator, value) is not IFunction method)
                throw EnvironmentRecord.Error("TypeError", "Iterator.concat requires iterable objects");
            return (value, method);
        }).ToArray();
        int index = 0;
        IteratorRecord? current = null;
        return new Helper(realm, Next, () => current?.Close(), () => current?.CloseAfterThrow());

        IValue? Next()
        {
            while (true)
            {
                if (current is null)
                {
                    if (index == sources.Length) return null;
                    (IValue source, IFunction method) = sources[index++];
                    current = IteratorRecord.Direct(method.Call(source, []));
                }
                if (current.TryStep(out IValue value)) return value;
                current = null;
            }
        }
    }

    private IValue Run(Operation mode, IValue receiver, IReadOnlyList<IValue> args)
    {
        if (!PropertyAccess.IsObject(receiver)) throw EnvironmentRecord.Error("TypeError", "The iterator receiver must be an object");
        IFunction? callback = null;
        double limit = 0;
        ScriptException? invalid = null;
        try
        {
            if (mode is Operation.Take or Operation.Drop)
            {
                limit = Math.Truncate(Operations.ToArithmetic(Arguments.Get(args, 0)).AsDouble());
                if (double.IsNaN(limit) || limit < 0)
                    throw EnvironmentRecord.Error("RangeError", "Expected a nonnegative iterator limit");
            }
            else if (mode != Operation.ToArray)
                callback = Arguments.Get(args, 0) as IFunction ??
                    throw EnvironmentRecord.Error("TypeError", "Expected an iterator callback");
        }
        catch (ScriptException error) { invalid = error; }
        if (invalid is not null)
        {
            // Closed after the .NET catch block, which runs at the depth of the throw (see IteratorRecord.CloseAndRethrow).
            IteratorRecord.CloseAfterValidationError(receiver);
            ExceptionDispatchInfo.Throw(invalid);
        }

        IteratorRecord iterator = IteratorRecord.Direct(receiver);
        return mode is Operation.Map or Operation.Filter or Operation.Take or Operation.Drop or Operation.FlatMap
            ? CreateHelper(mode, iterator, callback, limit)
            : Consume(mode, iterator, callback, args);
    }

    private IValue CreateHelper(Operation mode, IteratorRecord outer, IFunction? callback, double remaining)
    {
        IteratorRecord? inner = null;
        long index = 0;
        return new Helper(realm, Next, Close, CloseAfterThrow);

        IValue? Next()
        {
            if (mode == Operation.Take && remaining <= 0)
            {
                outer.Close();
                return null;
            }
            if (mode == Operation.Drop)
            {
                while (remaining > 0)
                {
                    if (!outer.TryStep(out _, readValue: false)) return null;
                    remaining--;
                }
            }
            while (true)
            {
                if (inner is not null)
                {
                    if (inner.TryStep(out IValue element)) return element;
                    inner = null;
                }
                if (!outer.TryStep(out IValue value)) return null;
                if (mode is Operation.Take or Operation.Drop)
                {
                    remaining--;
                    return value;
                }
                IValue mapped = callback!.Call(UndefinedValue.Instance, [value, new IntegerValue(index++)]);
                if (mode == Operation.Map) return mapped;
                if (mode == Operation.Filter)
                {
                    if (mapped.AsBool()) return value;
                }
                else inner = IteratorRecord.Flatten(mapped, allowString: false);
            }
        }

        void CloseAfterThrow()
        {
            inner?.CloseAfterThrow();
            outer.CloseAfterThrow();
        }

        void Close()
        {
            ScriptException? thrown = null;
            try { inner?.Close(); }
            catch (ScriptException error) { thrown = error; }
            if (thrown is not null) throw outer.CloseAndRethrow(thrown);
            outer.Close();
        }
    }

    private static IValue Consume(Operation mode, IteratorRecord iterator, IFunction? callback, IReadOnlyList<IValue> args)
    {
        List<IValue>? items = mode == Operation.ToArray ? [] : null;
        long index = 0;
        IValue accumulator = Arguments.Get(args, 1);
        if (mode == Operation.Reduce && args.Count < 2)
        {
            if (!iterator.TryStep(out accumulator))
                throw EnvironmentRecord.Error("TypeError", "Cannot reduce an empty iterator without an initial value");
            index++;
        }
        ScriptException? thrown = null;
        try
        {
            while (iterator.TryStep(out IValue item))
            {
                if (items is not null)
                {
                    items.Add(item);
                    continue;
                }
                IValue position = new IntegerValue(index++);
                if (mode == Operation.Reduce)
                {
                    accumulator = callback!.Call(UndefinedValue.Instance, [accumulator, item, position]);
                    continue;
                }
                IValue result = callback!.Call(UndefinedValue.Instance, [item, position]);
                if (mode == Operation.ForEach) continue;
                bool matches = result.AsBool();
                if (mode == Operation.Every ? matches : !matches) continue;
                iterator.Close();
                return mode == Operation.Find ? item : BooleanValue.From(matches);
            }
        }
        catch (ScriptException error) { thrown = error; }
        if (thrown is not null) throw iterator.CloseAndRethrow(thrown);
        return mode switch
        {
            Operation.ToArray => new ListValue(items!),
            Operation.Reduce => accumulator,
            Operation.Every => BooleanValue.True,
            Operation.Some => BooleanValue.False,
            _ => UndefinedValue.Instance,
        };
    }

    private sealed class WrappedIterator(IValue prototype, IteratorRecord iterator) : ObjectValue(prototype)
    {
        public IteratorRecord Iterator { get; } = iterator;
    }

    private sealed class Helper(Realm owner, Func<IValue?> step, Action close, Action closeAfterThrow)
        : ObjectValue(owner.IteratorHelperPrototype)
    {
        private enum State { SuspendedStart, SuspendedYield, Executing, Completed }
        private State state;

        public IValue Next()
        {
            CheckNotExecuting();
            if (state != State.Completed)
            {
                state = State.Executing;
                using IDisposable scope = owner.Enter();
                try
                {
                    // The helper is still executing while it closes, after the .NET catch block has unwound.
                    ScriptException? thrown = null;
                    try
                    {
                        if (step() is IValue value)
                        {
                            state = State.SuspendedYield;
                            return GeneratorValue.Result(value, false);
                        }
                    }
                    catch (ScriptException error) { thrown = error; }
                    if (thrown is not null)
                    {
                        closeAfterThrow();
                        ExceptionDispatchInfo.Throw(thrown);
                    }
                }
                finally
                {
                    if (state == State.Executing) state = State.Completed;
                }
            }
            return GeneratorValue.Result(UndefinedValue.Instance, true);
        }

        public IValue Return()
        {
            CheckNotExecuting();
            if (state == State.SuspendedStart)
            {
                state = State.Completed;
                close();
            }
            else if (state == State.SuspendedYield)
            {
                state = State.Executing;
                using IDisposable scope = owner.Enter();
                try { close(); }
                finally { state = State.Completed; }
            }
            return GeneratorValue.Result(UndefinedValue.Instance, true);
        }

        private void CheckNotExecuting()
        {
            if (state == State.Executing) throw EnvironmentRecord.Error("TypeError", "The iterator helper is already executing");
        }
    }
}

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal static class AtomicsMethods
{
    private static readonly ConditionalWeakTable<ArrayBufferValue.BackingStore, Dictionary<int, LinkedList<Waiter>>> waiters = new();
    private static readonly StringValue ok = new("ok");
    private static readonly StringValue timedOut = new("timed-out");
    private static readonly StringValue notEqual = new("not-equal");

    internal static ObjectValue Create(Realm realm)
    {
        ObjectValue atomics = new(realm.ObjectPrototype);
        atomics.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("Atomics"), false, false, true);
        Add("load", 2, Load);
        Add("store", 3, Store);
        Add("compareExchange", 4, CompareExchange);
        Add("exchange", 3, args => Modify(args, (_, value) => value));
        Add("add", 3, args => Modify(args, (left, right) => left + right));
        Add("sub", 3, args => Modify(args, (left, right) => left - right));
        Add("and", 3, args => Modify(args, (left, right) => left & right));
        Add("or", 3, args => Modify(args, (left, right) => left | right));
        Add("xor", 3, args => Modify(args, (left, right) => left ^ right));
        Add("isLockFree", 1, args => BooleanValue.From(TypedArrayMethods.Integer(Arguments.Get(args, 0)) is 1 or 2 or 4 or 8));
        Add("notify", 3, Notify);
        Add("wait", 4, args => Wait(args, asynchronous: false));
        Add("waitAsync", 4, args => Wait(args, asynchronous: true));
        return atomics;

        void Add(string name, int arity, Func<IReadOnlyList<IValue>, IValue> invoke) =>
            atomics.DefineOwn(new StringValue(name), new NativeFunction(name, (_, args) => invoke(args)) { Arity = arity }.InRealm(realm),
                enumerable: false);
    }

    private static TypedArrayValue Validate(IValue value, bool waitable)
    {
        if (value is not TypedArrayValue array) throw BinaryData.TypeError("An integer typed array is required");
        array.Validate();
        bool valid = waitable ? array.Kind is TypedArrayKind.Int32 or TypedArrayKind.BigInt64 :
            array.Kind is not (TypedArrayKind.Float16 or TypedArrayKind.Float32 or TypedArrayKind.Float64 or TypedArrayKind.Uint8Clamped);
        return valid ? array : throw BinaryData.TypeError("The typed array has an incompatible element type");
    }

    private static int ByteIndex(TypedArrayValue array, IValue value)
    {
        int length = array.Length;
        long index = BinaryData.ToIndex(value, "atomic index");
        if (index >= length) throw BinaryData.RangeError("The atomic index is outside the typed array");
        return array.ViewOffset + (int)index * array.ElementSize;
    }

    private static (TypedArrayValue Array, int Index) Access(IReadOnlyList<IValue> args)
    {
        TypedArrayValue array = Validate(Arguments.Get(args, 0), waitable: false);
        return (array, ByteIndex(array, Arguments.Get(args, 1)));
    }

    private static byte[] Revalidate(TypedArrayValue array, int index)
    {
        array.Validate();
        byte[] bytes = array.Buffer.Data;
        if ((long)index + array.ElementSize > bytes.Length)
            throw BinaryData.RangeError("The atomic index is outside the buffer");
        return bytes;
    }

    private static IValue Load(IReadOnlyList<IValue> args)
    {
        (TypedArrayValue array, int index) = Access(args);
        lock (array.Buffer.SyncRoot) return Read(array, Revalidate(array, index), index);
    }

    private static IValue Store(IReadOnlyList<IValue> args)
    {
        (TypedArrayValue array, int index) = Access(args);
        IValue value = Arguments.Get(args, 2);
        IValue numeric = BinaryData.IsBigInt(array.Kind) ? new BigIntValue(BinaryData.ToBigInt(value))
            : Operations.FromDouble(TypedArrayMethods.Integer(value) + 0.0);
        object converted = BinaryData.Convert(array.Kind, numeric);
        lock (array.Buffer.SyncRoot)
            BinaryData.Write(Revalidate(array, index), index, converted, BitConverter.IsLittleEndian);
        return numeric;
    }

    private static IValue CompareExchange(IReadOnlyList<IValue> args)
    {
        (TypedArrayValue array, int index) = Access(args);
        object expected = BinaryData.Convert(array.Kind, Arguments.Get(args, 2));
        object replacement = BinaryData.Convert(array.Kind, Arguments.Get(args, 3));
        lock (array.Buffer.SyncRoot)
        {
            byte[] bytes = Revalidate(array, index);
            IValue previous = Read(array, bytes, index);
            if (Equals(expected, BinaryData.Convert(array.Kind, previous)))
                BinaryData.Write(bytes, index, replacement, BitConverter.IsLittleEndian);
            return previous;
        }
    }

    private static IValue Modify(IReadOnlyList<IValue> args, Func<BigInteger, BigInteger, BigInteger> operation)
    {
        (TypedArrayValue array, int index) = Access(args);
        object converted = BinaryData.Convert(array.Kind, Arguments.Get(args, 2));
        lock (array.Buffer.SyncRoot)
        {
            byte[] bytes = Revalidate(array, index);
            IValue previous = Read(array, bytes, index);
            BigInteger result = operation(AsInteger(previous), AsInteger(converted));
            IValue value = BinaryData.IsBigInt(array.Kind) ? new BigIntValue(result) : new IntegerValue((long)result);
            BinaryData.Write(bytes, index, BinaryData.Convert(array.Kind, value), BitConverter.IsLittleEndian);
            return previous;
        }
    }

    private static BigInteger AsInteger(IValue value) => value is BigIntValue big ? big.Value : new BigInteger(value.AsLong());

    private static BigInteger AsInteger(object value) => value switch
    {
        sbyte signedByte => signedByte,
        byte unsignedByte => unsignedByte,
        short signedShort => signedShort,
        ushort unsignedShort => unsignedShort,
        int signedInt => signedInt,
        uint unsignedInt => unsignedInt,
        long signedLong => signedLong,
        ulong unsignedLong => unsignedLong,
        _ => throw new InvalidOperationException("Expected a converted atomic integer"),
    };

    private static IValue Read(TypedArrayValue array, byte[] bytes, int index) =>
        BinaryData.Read(array.Kind, bytes, index, BitConverter.IsLittleEndian);

    private static IValue Wait(IReadOnlyList<IValue> args, bool asynchronous)
    {
        TypedArrayValue array = Validate(Arguments.Get(args, 0), waitable: true);
        ArrayBufferValue buffer = array.Buffer;
        if (!buffer.IsShared) throw BinaryData.TypeError("Atomics.wait requires shared memory");
        int index = ByteIndex(array, Arguments.Get(args, 1));
        object expected = BinaryData.Convert(array.Kind, Arguments.Get(args, 2));
        double timeout = Operations.ToArithmetic(Arguments.Get(args, 3)).AsDouble();
        timeout = double.IsNaN(timeout) ? double.PositiveInfinity : Math.Max(0, timeout);
        EventLoop loop = EventLoop.Current;
        if (!asynchronous && !loop.CanBlock) throw BinaryData.TypeError("This agent cannot block");

        lock (buffer.SyncRoot)
        {
            if (!Equals(expected, BinaryData.Convert(array.Kind, Read(array, buffer.Data, index))))
                return asynchronous ? WaitResult(false, notEqual) : notEqual;
            if (timeout == 0) return asynchronous ? WaitResult(false, timedOut) : timedOut;
            Dictionary<int, LinkedList<Waiter>> lists = waiters.GetOrCreateValue(buffer.Memory);
            if (!lists.TryGetValue(index, out LinkedList<Waiter>? queue)) lists.Add(index, queue = new());
            Waiter waiter = new(buffer, index, timeout, asynchronous ? loop : null, Realm.Current);
            waiter.Node = queue.AddLast(waiter);
            if (asynchronous)
            {
                waiter.Schedule();
                return WaitResult(true, waiter.Promise!);
            }
            try
            {
                while (waiter.Node.List is not null)
                {
                    int remaining = waiter.RemainingMilliseconds;
                    if (remaining == 0) waiter.Complete(timedOut);
                    else Monitor.Wait(buffer.SyncRoot, double.IsPositiveInfinity(timeout) ? Timeout.Infinite : remaining);
                }
            }
            finally { if (waiter.Node.List is not null) waiter.Complete(timedOut); }
            return waiter.Result!;
        }
    }

    private static ObjectValue WaitResult(bool asynchronous, IValue value)
    {
        ObjectValue result = Realm.NewObject();
        result.DefineOwn(new StringValue("async"), BooleanValue.From(asynchronous));
        result.DefineOwn(new StringValue("value"), value);
        return result;
    }

    private static IValue Notify(IReadOnlyList<IValue> args)
    {
        TypedArrayValue array = Validate(Arguments.Get(args, 0), waitable: true);
        int index = ByteIndex(array, Arguments.Get(args, 1));
        double limit = Arguments.IsMissing(args, 2) ? double.PositiveInfinity :
            Math.Max(0, TypedArrayMethods.Integer(args[2]));
        ArrayBufferValue buffer = array.Buffer;
        if (!buffer.IsShared) return new IntegerValue(0);
        lock (buffer.SyncRoot)
        {
            if (!waiters.TryGetValue(buffer.Memory, out Dictionary<int, LinkedList<Waiter>>? lists) ||
                !lists.TryGetValue(index, out LinkedList<Waiter>? queue))
                return new IntegerValue(0);
            int notified = 0;
            while (notified < limit && queue.First is { } first)
            {
                first.Value.Complete(ok);
                notified++;
            }
            return new IntegerValue(notified);
        }
    }

    private sealed class Waiter(ArrayBufferValue buffer, int index, double timeout, EventLoop? loop, Realm realm)
    {
        private readonly long started = Stopwatch.GetTimestamp();
        private Timer? timer;

        internal LinkedListNode<Waiter> Node { get; set; } = null!;
        internal PromiseValue? Promise { get; } = loop is null ? null : new PromiseValue();
        internal StringValue? Result { get; private set; }

        internal int RemainingMilliseconds =>
            (int)Math.Clamp(Math.Ceiling(timeout - Stopwatch.GetElapsedTime(started).TotalMilliseconds), 0, int.MaxValue);

        internal void Schedule()
        {
            loop!.TrackExternalJob();
            if (!double.IsPositiveInfinity(timeout))
                timer = new Timer(Deadline, null, RemainingMilliseconds, Timeout.Infinite);
        }

        private void Deadline(object? state)
        {
            lock (buffer.SyncRoot)
            {
                if (Node.List is null) return;
                int delay = RemainingMilliseconds;
                if (delay == 0) Complete(timedOut);
                else timer!.Change(delay, Timeout.Infinite);
            }
        }

        internal void Complete(StringValue result)
        {
            LinkedList<Waiter> queue = Node.List!;
            queue.Remove(Node);
            if (queue.Count == 0) waiters.GetOrCreateValue(buffer.Memory).Remove(index);
            Result = result;
            if (loop is null) Monitor.PulseAll(buffer.SyncRoot);
            else
            {
                timer?.Dispose();
                loop.CompleteExternalJob(() =>
                {
                    using IDisposable scope = realm.Enter();
                    Promise!.Resolve(result);
                });
            }
        }
    }
}

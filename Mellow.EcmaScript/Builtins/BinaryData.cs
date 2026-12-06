using System.Buffers.Binary;
using System.Numerics;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>The element types a typed array or a <c>DataView</c> can read and write.</summary>
    public enum TypedArrayKind
    {
        Int8, Uint8, Uint8Clamped, Int16, Uint16, Int32, Uint32, Float32, Float64, BigInt64, BigUint64, Float16,
    }

    /// <summary>
    /// The <c>ArrayBuffer</c>, <c>DataView</c> and typed array constructors (<c>Int8Array</c>, <c>Uint8Array</c>,
    /// <c>Uint8ClampedArray</c>, <c>Int16Array</c>, <c>Uint16Array</c>, <c>Int32Array</c>, <c>Uint32Array</c>,
    /// <c>Float32Array</c>, <c>Float64Array</c>, <c>BigInt64Array</c> and <c>BigUint64Array</c>), and the conversions
    /// between numbers and their bytes that they share.
    /// </summary>
    public static class BinaryData
    {
        public static int Size(TypedArrayKind kind) => kind switch
        {
            TypedArrayKind.Int8 or TypedArrayKind.Uint8 or TypedArrayKind.Uint8Clamped => 1,
            TypedArrayKind.Int16 or TypedArrayKind.Uint16 or TypedArrayKind.Float16 => 2,
            TypedArrayKind.Int32 or TypedArrayKind.Uint32 or TypedArrayKind.Float32 => 4,
            _ => 8,
        };

        public static string Name(TypedArrayKind kind) => kind + "Array";

        public static bool IsBigInt(TypedArrayKind kind) => kind is TypedArrayKind.BigInt64 or TypedArrayKind.BigUint64;

        internal static ScriptException RangeError(string message) => new ScriptException(new ErrorValue("RangeError", message));

        internal static ScriptException TypeError(string message) => new ScriptException(new ErrorValue("TypeError", message));

        /// <summary>Reads an element's bytes at <paramref name="offset"/> as a value.</summary>
        internal static IValue Read(TypedArrayKind kind, ReadOnlySpan<byte> bytes, bool littleEndian)
        {
            return kind switch
            {
                TypedArrayKind.Int8 => new IntegerValue((sbyte)bytes[0]),
                TypedArrayKind.Uint8 or TypedArrayKind.Uint8Clamped => new IntegerValue(bytes[0]),
                TypedArrayKind.Int16 => new IntegerValue(littleEndian ? BinaryPrimitives.ReadInt16LittleEndian(bytes) : BinaryPrimitives.ReadInt16BigEndian(bytes)),
                TypedArrayKind.Uint16 => new IntegerValue(littleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes)),
                TypedArrayKind.Int32 => new IntegerValue(littleEndian ? BinaryPrimitives.ReadInt32LittleEndian(bytes) : BinaryPrimitives.ReadInt32BigEndian(bytes)),
                TypedArrayKind.Uint32 => new IntegerValue(littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes)),
                TypedArrayKind.Float16 => Operations.FromDouble((double)(littleEndian ? BinaryPrimitives.ReadHalfLittleEndian(bytes) : BinaryPrimitives.ReadHalfBigEndian(bytes))),
                TypedArrayKind.Float32 => Operations.FromDouble(littleEndian ? BinaryPrimitives.ReadSingleLittleEndian(bytes) : BinaryPrimitives.ReadSingleBigEndian(bytes)),
                TypedArrayKind.Float64 => Operations.FromDouble(littleEndian ? BinaryPrimitives.ReadDoubleLittleEndian(bytes) : BinaryPrimitives.ReadDoubleBigEndian(bytes)),
                TypedArrayKind.BigInt64 => new BigIntValue(littleEndian ? BinaryPrimitives.ReadInt64LittleEndian(bytes) : BinaryPrimitives.ReadInt64BigEndian(bytes)),
                _ => new BigIntValue(littleEndian ? BinaryPrimitives.ReadUInt64LittleEndian(bytes) : BinaryPrimitives.ReadUInt64BigEndian(bytes)),
            };
        }

        /// <summary>
        /// Converts <paramref name="value"/> for an element of this kind, as JavaScript does: integers wrap around
        /// (300 in a <c>Uint8Array</c> is 44), <c>Uint8ClampedArray</c> clamps and rounds to even, and the BigInt
        /// kinds need a BigInt. Done before the bytes are written, so a conversion that throws leaves them as they were.
        /// </summary>
        internal static object Convert(TypedArrayKind kind, IValue value)
        {
            if (IsBigInt(kind))
            {
                BigInteger wrapped = ToBigInt(value) & ulong.MaxValue;
                return kind == TypedArrayKind.BigInt64 ? (object)unchecked((long)(ulong)wrapped) : (ulong)wrapped;
            }

            double number = Operations.ToArithmetic(value).AsDouble();
            switch (kind)
            {
                case TypedArrayKind.Float16: return (Half)number;
                case TypedArrayKind.Float32: return (float)number;
                case TypedArrayKind.Float64: return number;
                case TypedArrayKind.Uint8Clamped:
                    return double.IsNaN(number) ? (byte)0 : (byte)Math.Round(Math.Clamp(number, 0, 255), MidpointRounding.ToEven);
            }

            uint bits = double.IsFinite(number) ? unchecked((uint)(long)(Math.Truncate(number) % 4294967296.0)) : 0;
            return kind switch
            {
                TypedArrayKind.Int8 => unchecked((sbyte)bits),
                TypedArrayKind.Uint8 => unchecked((byte)bits),
                TypedArrayKind.Int16 => unchecked((short)bits),
                TypedArrayKind.Uint16 => unchecked((ushort)bits),
                TypedArrayKind.Int32 => unchecked((int)bits),
                _ => bits,
            };
        }

        internal static BigInteger ToBigInt(IValue value)
        {
            if (Realm.Current.IsStandards) return BigIntConstructor.ToBigInt(value);
            return value switch
            {
                BigIntValue big => big.Value,
                BooleanValue boolean => boolean.Value ? BigInteger.One : BigInteger.Zero,
                _ => throw TypeError($"Cannot convert {ValueFormatter.FormatNested(value)} to a BigInt"),
            };
        }

        /// <summary>Writes the bytes of a value returned by <see cref="Convert"/>.</summary>
        internal static void Write(Span<byte> bytes, object converted, bool littleEndian)
        {
            switch (converted)
            {
                case sbyte b: bytes[0] = unchecked((byte)b); break;
                case byte b: bytes[0] = b; break;
                case short s: if (littleEndian) BinaryPrimitives.WriteInt16LittleEndian(bytes, s); else BinaryPrimitives.WriteInt16BigEndian(bytes, s); break;
                case ushort s: if (littleEndian) BinaryPrimitives.WriteUInt16LittleEndian(bytes, s); else BinaryPrimitives.WriteUInt16BigEndian(bytes, s); break;
                case int i: if (littleEndian) BinaryPrimitives.WriteInt32LittleEndian(bytes, i); else BinaryPrimitives.WriteInt32BigEndian(bytes, i); break;
                case uint i: if (littleEndian) BinaryPrimitives.WriteUInt32LittleEndian(bytes, i); else BinaryPrimitives.WriteUInt32BigEndian(bytes, i); break;
                case Half h: if (littleEndian) BinaryPrimitives.WriteHalfLittleEndian(bytes, h); else BinaryPrimitives.WriteHalfBigEndian(bytes, h); break;
                case float f: if (littleEndian) BinaryPrimitives.WriteSingleLittleEndian(bytes, f); else BinaryPrimitives.WriteSingleBigEndian(bytes, f); break;
                case double d: if (littleEndian) BinaryPrimitives.WriteDoubleLittleEndian(bytes, d); else BinaryPrimitives.WriteDoubleBigEndian(bytes, d); break;
                case long l: if (littleEndian) BinaryPrimitives.WriteInt64LittleEndian(bytes, l); else BinaryPrimitives.WriteInt64BigEndian(bytes, l); break;
                case ulong l: if (littleEndian) BinaryPrimitives.WriteUInt64LittleEndian(bytes, l); else BinaryPrimitives.WriteUInt64BigEndian(bytes, l); break;
            }
        }

        /// <summary>A length or offset argument: a whole number from 0 up, or a <c>RangeError</c>.</summary>
        internal static int Index(IValue value, string what)
        {
            long index = ToIndex(value, what);
            return index <= int.MaxValue ? (int)index : throw RangeError($"Invalid {what}");
        }

        internal static long ToIndex(IValue value, string what)
        {
            if (value is UndefinedValue) return 0;
            double number = Operations.ToArithmetic(value).AsDouble();
            if (double.IsNaN(number)) return 0;
            number = Math.Truncate(number);
            if (number < 0 || number > 9007199254740991d) throw RangeError($"Invalid {what}");
            return (long)number;
        }

        #region ArrayBuffer

        /// <summary><c>new ArrayBuffer(byteLength)</c>, a block of bytes filled with zeros, and <c>ArrayBuffer.isView</c>.</summary>
        public static NativeFunction ArrayBufferConstructor { get; } = new NativeFunction("ArrayBuffer",
            (thisValue, args) => new ArrayBufferValue(new byte[Index(Arguments.Get(args, 0), "array buffer length")]),
            new[]
            {
                new KeyValuePair<string, IValue>("isView", new NativeFunction("isView", (thisValue, args) =>
                    BooleanValue.From(Arguments.Get(args, 0) is TypedArrayValue or DataViewValue))),
            }) { InstanceTest = value => value is ArrayBufferValue };

        #endregion

        #region Typed arrays

        private static readonly Dictionary<TypedArrayKind, NativeFunction> constructors =
            Enum.GetValues<TypedArrayKind>().Where(kind => kind != TypedArrayKind.Float16).ToDictionary(kind => kind, TypedArrayConstructor);

        /// <summary>The typed array constructors, by name.</summary>
        public static IEnumerable<KeyValuePair<string, IValue>> TypedArrayConstructors =>
            constructors.Select(entry => new KeyValuePair<string, IValue>(Name(entry.Key), entry.Value));

        internal static NativeFunction ConstructorFor(TypedArrayKind kind) => constructors[kind];

        /// <summary>
        /// <c>new Int8Array(...)</c> and the rest. The argument is a length (filled with zeros); another typed array,
        /// a list or any iterable, or an array-like, whose items are converted and copied; or an <c>ArrayBuffer</c>,
        /// with an optional byte offset and length, to view its bytes rather than copy them.
        /// </summary>
        private static NativeFunction TypedArrayConstructor(TypedArrayKind kind) => new NativeFunction(Name(kind),
            (thisValue, args) => Create(kind, args),
            new[]
            {
                new KeyValuePair<string, IValue>("BYTES_PER_ELEMENT", new IntegerValue(Size(kind))),
                new KeyValuePair<string, IValue>("of", new NativeFunction("of", (thisValue, args) => FromItems(kind, args.ToList()))),
                new KeyValuePair<string, IValue>("from", new NativeFunction("from", (thisValue, args) =>
                {
                    IValue source = Arguments.Get(args, 0);
                    IFunction? map = Arguments.IsMissing(args, 1) ? null : Arguments.Function(args, 1, Name(kind) + ".from");
                    List<IValue> items = Items(source);
                    if (map is not null) items = items.Select((item, index) => map.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index) })).ToList();
                    return FromItems(kind, items);
                })),
            })
            {
                InstanceTest = value => value is TypedArrayValue typed && typed.Kind == kind,
                PrototypeObject = () => Realm.Current.TypedArrayPrototype(kind),
                Arity = 3,
            };

        internal static TypedArrayValue Create(TypedArrayKind kind, IReadOnlyList<IValue> args)
        {
            IValue first = Arguments.Get(args, 0);
            int size = Size(kind);
            switch (first)
            {
                case ArrayBufferValue buffer:
                {
                    if (Realm.Current.IsStandards)
                    {
                        long byteOffset = ToIndex(Arguments.Get(args, 1), "offset");
                        if (byteOffset % size != 0) throw RangeError($"start offset of {Name(kind)} should be a multiple of {size}");
                        long? requested = Arguments.IsMissing(args, 2) ? null : ToIndex(args[2], "typed array length");
                        buffer.CheckAttached();
                        int bytes = buffer.ByteLength;
                        if (requested is long count)
                        {
                            if (byteOffset + count * size > bytes)
                                throw RangeError($"Invalid typed array length: {count}");
                        }
                        else
                        {
                            if (byteOffset > bytes || buffer.MaxLength is null && bytes % size != 0)
                                throw RangeError($"Invalid byte length or offset for {Name(kind)}");
                            if (buffer.MaxLength is null) requested = (bytes - byteOffset) / size;
                        }
                        return new TypedArrayValue(kind, buffer, (int)byteOffset, (int?)requested);
                    }
                    int offset = Index(Arguments.Get(args, 1), "offset");
                    if (offset % size != 0) throw RangeError($"start offset of {Name(kind)} should be a multiple of {size}");
                    int length;
                    if (Arguments.IsMissing(args, 2))
                    {
                        if (buffer.ByteLength % size != 0) throw RangeError($"byte length of {Name(kind)} should be a multiple of {size}");
                        if (offset > buffer.ByteLength) throw RangeError($"Start offset {offset} is outside the bounds of the buffer");
                        length = (buffer.ByteLength - offset) / size;
                    }
                    else
                    {
                        length = Index(Arguments.Get(args, 2), "typed array length");
                        if ((long)offset + (long)length * size > buffer.ByteLength) throw RangeError($"Invalid typed array length: {length}");
                    }
                    return new TypedArrayValue(kind, buffer, offset, length);
                }
                case UndefinedValue or NullValue:
                    return new TypedArrayValue(kind, 0);
            }
            if (!PropertyAccess.IsObject(first) && first is not ListValue and not TypedArrayValue)
            {
                int length = Index(first, "typed array length");
                if ((long)length * size > int.MaxValue) throw RangeError($"Invalid typed array length: {length}");
                return new TypedArrayValue(kind, length);
            }
            if (!Realm.Current.IsStandards) return FromItems(kind, Items(first));
            if (first is TypedArrayValue source)
            {
                source.Validate();
                if (IsBigInt(kind) != IsBigInt(source.Kind))
                    throw TypeError("Cannot copy between Number and BigInt typed arrays");
                int length = source.Length;
                TypedArrayValue copy = new(kind, length);
                if (source.Kind == kind) TypedArrayMethods.CopyBytes(source, 0, copy, 0, length, snapshot: true);
                else for (int index = 0; index < length; index++) copy.SetElement(index, source.GetElement(index));
                return copy;
            }
            if (IterableItems(first) is List<IValue> iterableItems) return FromItems(kind, iterableItems);
            int itemCount = ArrayLikeLength(first);
            TypedArrayValue result = new(kind, itemCount);
            for (int index = 0; index < itemCount; index++) result.SetElement(index, ArrayLikeItem(first, index));
            return result;
        }

        internal static List<IValue>? IterableItems(IValue source)
        {
            IValue method = PropertyAccess.Get(source, SymbolValue.Iterator, source);
            if (Operations.IsNullish(method)) return null;
            if (method is not IFunction function) throw TypeError("The iterator method is not callable");
            IteratorRecord iterator = IteratorRecord.Direct(function.Call(source, []));
            List<IValue> values = [];
            while (iterator.TryStep(out IValue value)) values.Add(value);
            return values;
        }

        internal static int ArrayLikeLength(IValue source)
        {
            double length = TypedArrayMethods.Integer(PropertyAccess.Get(source, new StringValue("length"), source));
            if (length > Array.MaxLength) throw RangeError("The typed array length is too large");
            return (int)Math.Max(0, length);
        }

        internal static IValue ArrayLikeItem(IValue source, int index) =>
            PropertyAccess.Get(source, new StringValue(index.ToString(System.Globalization.CultureInfo.InvariantCulture)), source);

        private static List<IValue> Items(IValue source)
        {
            if (Iteration.IsIterable(source)) return Iteration.Values(source, ValueFormatter.FormatNested(source)).ToList();
            if (Operations.IsNullish(source)) throw TypeError($"{source} is not iterable");
            long length = Operations.ToInteger(source[new StringValue("length")]);
            List<IValue> items = new List<IValue>();
            for (long i = 0; i < length; i++) items.Add(source[new IntegerValue(i)]);
            return items;
        }

        internal static TypedArrayValue FromItems(TypedArrayKind kind, IReadOnlyList<IValue> items)
        {
            TypedArrayValue array = new TypedArrayValue(kind, items.Count);
            for (int i = 0; i < items.Count; i++) array.SetElement(i, items[i]);
            return array;
        }

        #endregion

        #region DataView

        /// <summary><c>new DataView(buffer, byteOffset?, byteLength?)</c>, for reading and writing numbers of any type at any offset.</summary>
        public static NativeFunction DataViewConstructor { get; } = new NativeFunction("DataView", (thisValue, args) =>
        {
            ArrayBufferValue buffer = Arguments.Get(args, 0) as ArrayBufferValue ?? throw TypeError("First argument to DataView constructor must be an ArrayBuffer");
            int offset = Index(Arguments.Get(args, 1), "DataView offset");
            if (offset > buffer.ByteLength) throw RangeError($"Start offset {offset} is outside the bounds of the buffer");
            int length = Arguments.IsMissing(args, 2) ? buffer.ByteLength - offset : Index(Arguments.Get(args, 2), "DataView length");
            if ((long)offset + length > buffer.ByteLength) throw RangeError($"Invalid DataView length {length}");
            return new DataViewValue(buffer, offset, length);
        }) { InstanceTest = value => value is DataViewValue };

        #endregion
    }

    /// <summary>What <c>new ArrayBuffer(n)</c> gives: <c>n</c> bytes, which typed arrays and <c>DataView</c>s read and write.</summary>
    public sealed class ArrayBufferValue : IValue
    {
        public ArrayBufferValue(byte[] data)
            : this(data, null, Realm.Current.IsStandards ? Realm.Current.BinaryIntrinsics.BufferPrototype : null)
        { }

        internal ArrayBufferValue(byte[] data, long? maxLength, IValue? prototype)
            : this(new BackingStore { Bytes = data }, maxLength, false, prototype)
        { }

        internal ArrayBufferValue(SharedBufferMemory data, long? maxLength, IValue prototype)
            : this(new BackingStore { Shared = data }, maxLength, true, prototype)
        { }

        private ArrayBufferValue(BackingStore memory, long? maxLength, bool shared, IValue? prototype)
        {
            Memory = memory;
            MaxLength = maxLength;
            IsShared = shared;
            if (prototype is not null) OwnPropertyStore = new ObjectValue(prototype);
        }

        internal sealed class BackingStore
        {
            internal volatile byte[]? Bytes;
            internal SharedBufferMemory? Shared { get; init; }
        }

        internal BackingStore Memory { get; }
        /// <summary>The backing bytes of an ArrayBuffer, or a snapshot of a SharedArrayBuffer.</summary>
        public byte[] Data => SharedMemory is null ? Memory.Bytes ?? [] : ReadBytes(0, ByteLength);
        internal SharedBufferMemory? SharedMemory => Memory.Shared;
        internal int ByteLength => SharedMemory?.ByteLength ?? Memory.Bytes?.Length ?? 0;
        internal long? MaxLength { get; }
        internal bool IsShared { get; }
        internal bool IsDetached => !IsShared && Memory.Bytes is null;
        internal ObjectValue? OwnPropertyStore { get; }
        internal object SyncRoot => Memory;

        internal ArrayBufferValue Share()
        {
            if (!IsShared) throw BinaryData.TypeError("Expected a SharedArrayBuffer");
            return new ArrayBufferValue(Memory, MaxLength, true, Realm.Current.BinaryIntrinsics.SharedPrototype);
        }

        internal void CheckAttached()
        {
            if (IsDetached) throw BinaryData.TypeError("The ArrayBuffer is detached");
        }

        /// <summary>Detaches the backing memory from this buffer and its views.</summary>
        public void Detach()
        {
            if (IsShared) throw BinaryData.TypeError("SharedArrayBuffer cannot be detached");
            Memory.Bytes = null;
        }

        internal void Resize(long length)
        {
            lock (SyncRoot)
            {
                CheckAttached();
                int currentLength = ByteLength;
                if (length > MaxLength || IsShared && length < currentLength)
                    throw BinaryData.RangeError("Invalid new buffer length");
                if (length == currentLength) return;
                if (SharedMemory is SharedBufferMemory shared)
                {
                    StandardsBinaryData.CheckLength(length, MaxLength);
                    try { shared.Grow((int)length); }
                    catch (OutOfMemoryException) { throw BinaryData.RangeError("Unable to grow the buffer"); }
                    return;
                }
                byte[] current = Data;
                byte[] resized = StandardsBinaryData.Allocate(length, MaxLength);
                Array.Copy(current, resized, Math.Min(resized.Length, current.Length));
                Memory.Bytes = resized;
            }
        }

        internal IValue ReadElement(TypedArrayKind kind, int offset, bool littleEndian)
        {
            int size = BinaryData.Size(kind);
            if (SharedMemory is not SharedBufferMemory shared)
                return BinaryData.Read(kind, Data.AsSpan(offset, size), littleEndian);
            Span<byte> bytes = stackalloc byte[size];
            shared.CopyTo(offset, bytes);
            return BinaryData.Read(kind, bytes, littleEndian);
        }

        internal void WriteElement(TypedArrayKind kind, int offset, object converted, bool littleEndian)
        {
            int size = BinaryData.Size(kind);
            if (SharedMemory is not SharedBufferMemory shared)
            {
                BinaryData.Write(Data.AsSpan(offset, size), converted, littleEndian);
                return;
            }
            Span<byte> bytes = stackalloc byte[size];
            BinaryData.Write(bytes, converted, littleEndian);
            shared.CopyFrom(offset, bytes);
        }

        internal byte[] ReadBytes(int offset, int count)
        {
            if (SharedMemory is not SharedBufferMemory shared) return Data.AsSpan(offset, count).ToArray();
            byte[] bytes = new byte[count];
            shared.CopyTo(offset, bytes);
            return bytes;
        }

        internal void WriteBytes(int offset, ReadOnlySpan<byte> bytes)
        {
            if (SharedMemory is SharedBufferMemory shared) shared.CopyFrom(offset, bytes);
            else bytes.CopyTo(Data.AsSpan(offset));
        }

        private static readonly NativeFunction slice = new NativeFunction("slice", (thisValue, args) =>
        {
            ArrayBufferValue buffer = thisValue as ArrayBufferValue ?? throw BinaryData.TypeError("slice called on something that isn't an ArrayBuffer");
            int start = Arguments.Position(args, 0, buffer.ByteLength, 0);
            int end = Arguments.Position(args, 1, buffer.ByteLength, buffer.ByteLength);
            return new ArrayBufferValue(buffer.ReadBytes(start, Math.Max(0, end - start)));
        });

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is not null ? OwnPropertyStore.Get(key, this) : key switch
            {
                StringValue { Value: "byteLength" } => new IntegerValue(ByteLength),
                StringValue { Value: "slice" } => slice,
                StringValue { Value: "constructor" } => BinaryData.ArrayBufferConstructor,
                _ when key == SymbolValue.ToStringTag => new StringValue("ArrayBuffer"),
                _ => UndefinedValue.Instance,
            };
            set => OwnPropertyStore?.TrySet(key, value, this);
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"ArrayBuffer {{ byteLength: {ByteLength} }}";
    }

    /// <summary>
    /// What <c>new DataView(buffer)</c> gives: methods such as <c>getInt16(offset, littleEndian?)</c> and
    /// <c>setFloat64(offset, value, littleEndian?)</c> that read and write numbers at any byte offset. Without
    /// <c>littleEndian</c>, the bytes are big-endian, as in JavaScript.
    /// </summary>
    public sealed class DataViewValue : IValue
    {
        public DataViewValue(ArrayBufferValue buffer, int byteOffset, int byteLength)
            : this(buffer, byteOffset, byteLength, Realm.Current.IsStandards ? Realm.Current.BinaryIntrinsics.ViewPrototype : null)
        { }

        internal DataViewValue(ArrayBufferValue buffer, int byteOffset, int? byteLength, IValue? prototype)
        {
            Buffer = buffer;
            this.byteOffset = byteOffset;
            this.byteLength = byteLength;
            if (prototype is not null) OwnPropertyStore = new ObjectValue(prototype);
        }

        private readonly int byteOffset;
        private readonly int? byteLength;
        internal ObjectValue? OwnPropertyStore { get; }
        public ArrayBufferValue Buffer { get; }
        public int ByteOffset { get { _ = ByteLength; return byteOffset; } }
        public int ByteLength => Length();

        private int Length()
        {
            int available = Buffer.ByteLength - byteOffset;
            if (Buffer.IsDetached || available < 0 || byteLength is int length && length > available)
                throw BinaryData.TypeError("The DataView is outside the bounds of its buffer");
            return byteLength ?? available;
        }

        private static readonly Dictionary<string, NativeFunction> methods = Enum.GetValues<TypedArrayKind>()
            .Where(kind => kind != TypedArrayKind.Uint8Clamped)
            .SelectMany(kind => new[] { Getter(kind), Setter(kind) })
            .ToDictionary(method => method.Name);

        internal static IEnumerable<NativeFunction> Methods => methods.Values;

        private static NativeFunction Getter(TypedArrayKind kind) => new NativeFunction("get" + kind, (thisValue, args) =>
        {
            DataViewValue view = This(thisValue, "get" + kind);
            long offset = ViewIndex(Arguments.Get(args, 0));
            bool littleEndian = Arguments.Get(args, 1).AsBool();
            lock (view.Buffer.SyncRoot)
                return view.Buffer.ReadElement(kind, view.Offset(offset, kind), littleEndian);
        }) { Arity = 1 };

        private static NativeFunction Setter(TypedArrayKind kind) => new NativeFunction("set" + kind, (thisValue, args) =>
        {
            DataViewValue view = This(thisValue, "set" + kind);
            long offset = ViewIndex(Arguments.Get(args, 0));
            if (view.OwnPropertyStore is null) view.Offset(offset, kind);
            object converted = BinaryData.Convert(kind, Arguments.Get(args, 1));
            bool littleEndian = Arguments.Get(args, 2).AsBool();
            lock (view.Buffer.SyncRoot)
                view.Buffer.WriteElement(kind, view.Offset(offset, kind), converted, littleEndian);
            return UndefinedValue.Instance;
        }) { Arity = 2 };

        private static long ViewIndex(IValue value) => Realm.Current.IsStandards
            ? BinaryData.ToIndex(value, "offset")
            : BinaryData.Index(value, "offset");

        private int Offset(long offset, TypedArrayKind kind)
        {
            if (offset + BinaryData.Size(kind) > Length()) throw BinaryData.RangeError("Offset is outside the bounds of the DataView");
            return byteOffset + (int)offset;
        }

        private static DataViewValue This(IValue thisValue, string name) => thisValue as DataViewValue
            ?? throw BinaryData.TypeError($"{name} called on something that isn't a DataView");

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is not null ? OwnPropertyStore.Get(key, this) : key switch
            {
                StringValue { Value: "buffer" } => Buffer,
                StringValue { Value: "byteOffset" } => new IntegerValue(ByteOffset),
                StringValue { Value: "byteLength" } => new IntegerValue(ByteLength),
                StringValue { Value: "constructor" } => BinaryData.DataViewConstructor,
                StringValue name when methods.TryGetValue(name.Value, out NativeFunction? method) => method,
                _ when key == SymbolValue.ToStringTag => new StringValue("DataView"),
                _ => UndefinedValue.Instance,
            };
            set => OwnPropertyStore?.TrySet(key, value, this);
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"DataView {{ byteLength: {ByteLength}, byteOffset: {ByteOffset} }}";
    }

    /// <summary>
    /// What <c>new Uint8Array(...)</c> and the other typed array constructors give: a fixed-length list of numbers
    /// of one type (BigInts for <c>BigInt64Array</c> and <c>BigUint64Array</c>), stored as bytes in an
    /// <c>ArrayBuffer</c> that other typed arrays and <c>DataView</c>s can share. Elements are read and written by
    /// index, converted as they're stored; reading or writing outside the array does nothing. It has most of the
    /// array methods; those that make a new array (<c>map</c>, <c>filter</c>, <c>slice</c>) make a typed array of
    /// the same kind, while <c>subarray</c> gives a view of the same bytes.
    /// </summary>
    public sealed class TypedArrayValue : IIterable
    {
        private ObjectValue? properties;
        internal TypedArrayValue(TypedArrayKind kind, int length)
            : this(kind, new ArrayBufferValue(StandardsBinaryData.Allocate((long)length * BinaryData.Size(kind), null)), 0, length) { }

        public TypedArrayValue(TypedArrayKind kind, ArrayBufferValue buffer, int byteOffset, int length)
            : this(kind, buffer, byteOffset, (int?)length)
        { }

        internal TypedArrayValue(TypedArrayKind kind, ArrayBufferValue buffer, int byteOffset, int? length)
        {
            Kind = kind;
            Buffer = buffer;
            ViewOffset = byteOffset;
            FixedLength = length;
            if (Realm.Current.IsStandards) properties = new ObjectValue(Realm.Current.TypedArrayPrototype(kind));
        }

        public TypedArrayKind Kind { get; }
        public ArrayBufferValue Buffer { get; }
        internal int ViewOffset { get; }
        internal int? FixedLength { get; }
        internal bool HasFixedIndices => FixedLength.HasValue && (Buffer.IsShared || Buffer.MaxLength is null);
        internal bool IsOutOfBounds => ViewLength() < 0;
        internal void Validate()
        {
            if (IsOutOfBounds) throw BinaryData.TypeError("The typed array is outside the bounds of its buffer");
        }
        public int ByteOffset => IsOutOfBounds ? 0 : ViewOffset;
        public int Length => Math.Max(ViewLength(), 0);
        public int ElementSize => BinaryData.Size(Kind);

        internal bool IsExotic => properties is not null || Realm.Current.IsStandards;
        internal ObjectValue OwnPropertyStore => properties ??= new ObjectValue(Realm.Current.TypedArrayPrototype(Kind));

        internal static void InitializePrototype(ObjectValue prototype)
        {
            foreach (string name in TypedArrayMethods.Names)
            {
                IValue method = name == "toString" && Realm.Current.IsStandards
                    ? Realm.Current.ArrayToStringMethod : TypedArrayMethods.Get(name);
                if (method is NativeFunction native && Realm.Current.IsStandards && name != "toString")
                    method = native.InRealm(Realm.Current);
                prototype.DefineOwn(new StringValue(name), method, enumerable: false);
            }
            AddGetter("length", array => new IntegerValue(array.Length));
            AddGetter("byteLength", array => new IntegerValue(array.Length * array.ElementSize));
            AddGetter("byteOffset", array => new IntegerValue(array.ByteOffset));
            AddGetter("buffer", array => array.Buffer);
            prototype.DefineAccessor(SymbolValue.ToStringTag, new NativeFunction("get [Symbol.toStringTag]", (receiver, _) =>
                receiver is TypedArrayValue array ? new StringValue(BinaryData.Name(array.Kind)) : UndefinedValue.Instance),
                null, enumerable: false);
            prototype.DefineOwn(SymbolValue.Iterator, prototype[new StringValue("values")], enumerable: false);

            void AddGetter(string name, Func<TypedArrayValue, IValue> read) =>
                prototype.DefineAccessor(new StringValue(name), new NativeFunction($"get {name}", (receiver, _) =>
                    receiver is TypedArrayValue array ? read(array) : throw BinaryData.TypeError($"Invalid {name} receiver")),
                    null, enumerable: false);
        }

        private int ViewLength()
        {
            int available = Buffer.ByteLength - ViewOffset;
            if (Buffer.IsDetached || available < 0) return -1;
            int count = available / ElementSize;
            return FixedLength is int length ? length <= count ? length : -1 : count;
        }

        public IValue GetElement(int index)
        {
            lock (Buffer.SyncRoot)
            {
                return index >= 0 && index < ViewLength()
                    ? Buffer.ReadElement(Kind, ViewOffset + index * ElementSize, BitConverter.IsLittleEndian)
                    : UndefinedValue.Instance;
            }
        }

        public void SetElement(int index, IValue value)
        {
            object converted = BinaryData.Convert(Kind, value);
            SetConverted(index, converted);
        }

        internal void SetConverted(int index, object converted)
        {
            lock (Buffer.SyncRoot)
            {
                if (index >= 0 && index < ViewLength())
                    Buffer.WriteElement(Kind, ViewOffset + index * ElementSize, converted, BitConverter.IsLittleEndian);
            }
        }

        public IEnumerable<IValue> Iterate()
        {
            for (int i = 0; i < Length; i++) yield return GetElement(i);
        }

        internal List<IValue> Elements() => Iterate().ToList();

        /// <summary>The index a key names, if it's a whole number; otherwise null, so the key is an ordinary property name.</summary>
        private static double? Index(IValue key) => key switch
        {
            IntegerValue integer => integer.Value,
            NumberValue number => number.Value,
            StringValue text when text.Value.Length > 0 && (char.IsAsciiDigit(text.Value[0]) || text.Value[0] == '-')
                && double.TryParse(text.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed)
                && Operations.AsString(Operations.FromDouble(parsed)) == text.Value => parsed,
            _ => null,
        };

        private static double? CanonicalIndex(IValue key)
        {
            if (key is not StringValue text) return Index(key);
            if (text.Value == "-0") return -0.0;
            double number = Operations.StringToNumber(text.Value);
            return Operations.AsString(Operations.FromDouble(number)) == text.Value ? number : null;
        }

        private bool IsElement(double index) =>
            IsNonnegativeInteger(index) && index < Length;

        private static bool IsNonnegativeInteger(double index) =>
            index >= 0 && index <= int.MaxValue && index == Math.Truncate(index) && !(index == 0 && double.IsNegative(index));

        internal PropertyDescriptor? GetOwnDescriptor(IValue key) => CanonicalIndex(key) is double index
            ? IsElement(index) ? new PropertyDescriptor(true, true, GetElement((int)index), true) : null
            : OwnPropertyStore.GetOwnDescriptor(key);

        internal bool HasProperty(IValue key) => CanonicalIndex(key) is double index ? IsElement(index)
            : OwnPropertyStore.HasOwn(key) || PropertyAccess.IsObject(OwnPropertyStore.Prototype) &&
                Operations.In(key, OwnPropertyStore.Prototype);

        internal IEnumerable<IValue> OwnKeys(bool includeHidden)
        {
            for (int index = 0; index < Length; index++)
                yield return new StringValue(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (IValue key in Reflection.OwnKeys(OwnPropertyStore, includeHidden)) yield return key;
        }

        internal IValue Get(IValue key, IValue receiver) => CanonicalIndex(key) is double index
            ? IsElement(index) ? GetElement((int)index) : UndefinedValue.Instance
            : OwnPropertyStore.Get(key, receiver);

        internal bool TrySet(IValue key, IValue value, IValue receiver)
        {
            if (CanonicalIndex(key) is not double index) return OwnPropertyStore.TrySet(key, value, receiver);
            bool isElement = IsElement(index);
            if (!ReferenceEquals(receiver, this)) return !isElement || ObjectOperations.SetReceiverData(receiver, key, value);
            SetElement(IsNonnegativeInteger(index) ? (int)index : -1, value);
            return true;
        }

        internal bool TryDelete(IValue key) => CanonicalIndex(key) is double index
            ? !IsElement(index) : OwnPropertyStore.TryDelete(key);

        internal bool TryDefine(IValue key, PropertyDescriptor descriptor)
        {
            if (CanonicalIndex(key) is not double index) return OwnPropertyStore.TryDefineProperty(key, descriptor);
            if (!IsElement(index) || descriptor.IsAccessor || descriptor.Configurable == false ||
                descriptor.Enumerable == false || descriptor.Writable == false) return false;
            if (descriptor.Value is not null) SetElement((int)index, descriptor.Value);
            return true;
        }

        public IValue this[IValue key]
        {
            get
            {
                if (IsExotic) return Get(key, this);
                if (Index(key) is double index)
                    return index >= 0 && index < Length && index == Math.Floor(index) ? GetElement((int)index) : UndefinedValue.Instance;
                return key switch
                {
                    StringValue { Value: "length" } => new IntegerValue(Length),
                    StringValue { Value: "byteLength" } => new IntegerValue(Length * ElementSize),
                    StringValue { Value: "byteOffset" } => new IntegerValue(ByteOffset),
                    StringValue { Value: "buffer" } => Buffer,
                    StringValue { Value: "BYTES_PER_ELEMENT" } => new IntegerValue(ElementSize),
                    StringValue { Value: "constructor" } => BinaryData.ConstructorFor(Kind),
                    StringValue name => TypedArrayMethods.Get(name.Value),
                    _ when key == SymbolValue.Iterator => Iteration.IteratorMethod,
                    _ when key == SymbolValue.ToStringTag => new StringValue(BinaryData.Name(Kind)),
                    _ => UndefinedValue.Instance,
                };
            }
            set
            {
                if (IsExotic)
                {
                    if (!TrySet(key, value, this)) throw BinaryData.TypeError($"Cannot assign typed array property '{key}'");
                    return;
                }
                if (Index(key) is double index)
                {
                    if (index == Math.Floor(index) && index >= 0 && index < Length) SetElement((int)index, value);
                    else BinaryData.Convert(Kind, value);
                }
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        /// <summary>As JavaScript consoles show it: <c>Uint8Array(3) [1, 2, 3]</c>.</summary>
        public override string ToString() =>
            $"{BinaryData.Name(Kind)}({Length}) [{string.Join(", ", Iterate().Select(ValueFormatter.FormatNested))}]";
    }
}

using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed class StandardsBinaryData
{
    private readonly NativeFunction bufferConstructor;
    private readonly NativeFunction sharedConstructor;
    private readonly NativeFunction viewConstructor;
    private readonly Dictionary<TypedArrayKind, ObjectValue> typedPrototypes = [];
    private readonly Dictionary<TypedArrayKind, NativeFunction> typedConstructors = [];

    internal ObjectValue BufferPrototype { get; }
    internal ObjectValue ViewPrototype { get; }

    internal StandardsBinaryData(Realm realm)
    {
        BufferPrototype = new ObjectValue(realm.ObjectPrototype);
        ObjectValue sharedPrototype = new(realm.ObjectPrototype);
        ViewPrototype = new ObjectValue(realm.ObjectPrototype);
        bufferConstructor = CreateBufferConstructor("ArrayBuffer", BufferPrototype, shared: false);
        sharedConstructor = CreateBufferConstructor("SharedArrayBuffer", sharedPrototype, shared: true);
        viewConstructor = new Constructor("DataView", 1, realm, ViewPrototype, CreateView);

        FillBufferPrototype(BufferPrototype, bufferConstructor, shared: false);
        FillBufferPrototype(sharedPrototype, sharedConstructor, shared: true);
        AddStaticMethod(bufferConstructor, Method("isView", 1, (_, args) =>
            BooleanValue.From(Arguments.Get(args, 0) is TypedArrayValue or DataViewValue)));

        InitializePrototype(ViewPrototype, viewConstructor);
        AddGetter(ViewPrototype, "buffer", receiver => View(receiver).Buffer);
        AddGetter(ViewPrototype, "byteLength", receiver => new IntegerValue(View(receiver).ByteLength));
        AddGetter(ViewPrototype, "byteOffset", receiver => new IntegerValue(View(receiver).ByteOffset));
        foreach (NativeFunction method in DataViewValue.Methods) AddMethod(ViewPrototype, method.InRealm(realm));

        ObjectValue typedPrototype = new(realm.ObjectPrototype);
        NativeFunction typedConstructor = new("TypedArray", (_, _) =>
            throw BinaryData.TypeError("TypedArray cannot be called directly"))
        {
            FunctionRealm = realm,
            PrototypeObject = () => typedPrototype,
            IsRealmConstructor = true,
        };
        InitializePrototype(typedPrototype, typedConstructor, addTag: false);
        TypedArrayValue.InitializePrototype(typedPrototype);
        AddSpecies(typedConstructor);
        AddStaticMethod(typedConstructor, Method("from", 1, TypedFrom));
        AddStaticMethod(typedConstructor, Method("of", 0, (receiver, args) => CreateTypedArray(receiver, args)));
        foreach (TypedArrayKind kind in Enum.GetValues<TypedArrayKind>())
        {
            ObjectValue concretePrototype = new(typedPrototype);
            NativeFunction concrete = new Constructor(BinaryData.Name(kind), 3, realm, concretePrototype, (args, target) =>
            {
                IValue first = Arguments.Get(args, 0);
                if (!PropertyAccess.IsObject(first) && first is not (UndefinedValue or NullValue))
                    args = [new IntegerValue(BinaryData.ToIndex(first, "typed array length"))];
                IValue prototype = PrototypeFrom(target, binary => binary.TypedPrototype(kind));
                TypedArrayValue instance = BinaryData.Create(kind, args);
                instance.OwnPropertyStore.Prototype = prototype;
                return instance;
            }) { FunctionParent = typedConstructor };
            InitializePrototype(concretePrototype, concrete, addTag: false);
            IValue size = new IntegerValue(BinaryData.Size(kind));
            concretePrototype.DefineDataProperty(new StringValue("BYTES_PER_ELEMENT"), size, false, false, false);
            realm.NativeProperties(concrete).DefineDataProperty(new StringValue("BYTES_PER_ELEMENT"), size, false, false, false);
            if (kind == TypedArrayKind.Uint8) Uint8ArrayMethods.Initialize(realm, concrete, concretePrototype);
            typedPrototypes.Add(kind, concretePrototype);
            typedConstructors.Add(kind, concrete);
        }

        NativeFunction CreateBufferConstructor(string name, ObjectValue prototype, bool shared) =>
            new Constructor(name, 1, realm, prototype, (args, target) =>
            {
                long length = BinaryData.ToIndex(Arguments.Get(args, 0), "buffer length");
                IValue options = Arguments.Get(args, 1);
                IValue maximum = PropertyAccess.IsObject(options) ? options[new StringValue("maxByteLength")] : UndefinedValue.Instance;
                long? maxLength = maximum is UndefinedValue ? null : BinaryData.ToIndex(maximum, "maximum buffer length");
                if (length > maxLength) throw BinaryData.RangeError("Buffer length exceeds its maximum");
                IValue resultPrototype = PrototypeFrom(target, binary => shared ? binary.SharedPrototype : binary.BufferPrototype);
                if (!shared) return new ArrayBufferValue(Allocate(length, maxLength), maxLength, resultPrototype);
                CheckLength(length, maxLength);
                try { return new ArrayBufferValue(new SharedBufferMemory((int)length), maxLength, resultPrototype); }
                catch (OutOfMemoryException) { throw BinaryData.RangeError("Unable to allocate the buffer"); }
            });

        void FillBufferPrototype(ObjectValue prototype, NativeFunction constructor, bool shared)
        {
            InitializePrototype(prototype, constructor);
            AddSpecies(constructor);
            AddGetter(prototype, "byteLength", receiver => new IntegerValue(Buffer(receiver, shared).ByteLength));
            AddGetter(prototype, "maxByteLength", receiver =>
            {
                ArrayBufferValue buffer = Buffer(receiver, shared);
                return new IntegerValue(buffer.IsDetached ? 0 : buffer.MaxLength ?? buffer.ByteLength);
            });
            AddGetter(prototype, shared ? "growable" : "resizable", receiver =>
                BooleanValue.From(Buffer(receiver, shared).MaxLength.HasValue));
            AddMethod(prototype, Method(shared ? "grow" : "resize", 1, (receiver, args) =>
            {
                ArrayBufferValue buffer = Buffer(receiver, shared);
                if (!buffer.MaxLength.HasValue) throw BinaryData.TypeError("This buffer has a fixed length");
                buffer.Resize(BinaryData.ToIndex(Arguments.Get(args, 0), "new buffer length"));
                return UndefinedValue.Instance;
            }));
            AddMethod(prototype, Method("slice", 2, (receiver, args) => Slice(receiver, args, constructor, shared)));
            if (shared) return;
            AddGetter(prototype, "detached", receiver => BooleanValue.From(Buffer(receiver, false).IsDetached));
            AddMethod(prototype, Method("transfer", 0, (receiver, args) => Transfer(receiver, args, preserveResizable: true)));
            AddMethod(prototype, Method("transferToFixedLength", 0, (receiver, args) => Transfer(receiver, args, preserveResizable: false)));
        }

        NativeFunction Method(string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> invoke) =>
            new NativeFunction(name, invoke) { Arity = arity }.InRealm(realm);

        void AddGetter(ObjectValue prototype, string name, Func<IValue, IValue> read) =>
            prototype.DefineAccessor(new StringValue(name), Method("get " + name, 0, (receiver, _) => read(receiver)),
                null, enumerable: false);

        void AddSpecies(NativeFunction constructor) =>
            realm.NativeProperties(constructor).DefineAccessor(SymbolValue.Species,
                Method("get [Symbol.species]", 0, (receiver, _) => receiver), null, enumerable: false);

        void AddStaticMethod(NativeFunction constructor, NativeFunction method) => AddMethod(realm.NativeProperties(constructor), method);
    }

    internal IValue SharedPrototype => sharedConstructor.PrototypeObject!();

    internal IEnumerable<(string Name, NativeFunction Constructor)> Constructors =>
        new[] { bufferConstructor, sharedConstructor, viewConstructor }.Concat(typedConstructors.Values)
            .Select(constructor => (constructor.Name, constructor));

    internal ObjectValue TypedPrototype(TypedArrayKind kind) => typedPrototypes[kind];

    internal NativeFunction TypedConstructor(TypedArrayKind kind) => typedConstructors[kind];

    private static void AddMethod(ObjectValue prototype, NativeFunction method) =>
        prototype.DefineOwn(new StringValue(method.Name), method, enumerable: false);

    private static void InitializePrototype(ObjectValue prototype, NativeFunction constructor, bool addTag = true)
    {
        prototype.DefineOwn(new StringValue("constructor"), constructor, enumerable: false);
        if (addTag)
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue(constructor.Name), false, false, true);
    }

    internal static byte[] Allocate(long length, long? maxLength)
    {
        CheckLength(length, maxLength);
        try { return new byte[(int)length]; }
        catch (OutOfMemoryException) { throw BinaryData.RangeError("Unable to allocate the buffer"); }
    }

    internal static void CheckLength(long length, long? maxLength)
    {
        if (length > maxLength || length > Array.MaxLength || maxLength > Array.MaxLength)
            throw BinaryData.RangeError("Invalid buffer length");
    }

    private static ArrayBufferValue Buffer(IValue receiver, bool shared) =>
        receiver is ArrayBufferValue buffer && buffer.IsShared == shared ? buffer :
            throw BinaryData.TypeError(shared ? "Expected a SharedArrayBuffer" : "Expected an ArrayBuffer");

    private static DataViewValue View(IValue receiver) => receiver as DataViewValue ??
        throw BinaryData.TypeError("Expected a DataView");

    private static IValue PrototypeFrom(IFunction target, Func<StandardsBinaryData, IValue> fallback)
    {
        IValue prototype = target[new StringValue("prototype")];
        return PropertyAccess.IsObject(prototype) ? prototype : fallback(CallOperations.RealmOf(target).BinaryIntrinsics);
    }

    private static ArrayBufferValue Slice(IValue receiver, IReadOnlyList<IValue> args, NativeFunction fallback, bool shared)
    {
        ArrayBufferValue source = Buffer(receiver, shared);
        source.CheckAttached();
        int length = source.ByteLength;
        int start = Arguments.Position(args, 0, length, 0);
        int end = Arguments.Position(args, 1, length, length);
        int count = Math.Max(end - start, 0);
        IFunction constructor = CallOperations.SpeciesConstructor(source, fallback);
        ArrayBufferValue result = Buffer(CallOperations.Construct(constructor, [new IntegerValue(count)], constructor), shared);
        result.CheckAttached();
        if (ReferenceEquals(source.Memory, result.Memory) || result.ByteLength < count)
            throw BinaryData.TypeError("Invalid result from buffer species constructor");
        source.CheckAttached();
        count = Math.Clamp(source.ByteLength - start, 0, count);
        if (shared) result.WriteBytes(0, source.ReadBytes(start, count));
        else if (count > 0) Array.Copy(source.Data, start, result.Data, 0, count);
        return result;
    }

    private ArrayBufferValue Transfer(IValue receiver, IReadOnlyList<IValue> args, bool preserveResizable)
    {
        ArrayBufferValue source = Buffer(receiver, false);
        long length = Arguments.IsMissing(args, 0) ? source.ByteLength : BinaryData.ToIndex(args[0], "new buffer length");
        source.CheckAttached();
        long? maxLength = preserveResizable ? source.MaxLength : null;
        byte[] bytes = Allocate(length, maxLength);
        Array.Copy(source.Data, bytes, Math.Min(bytes.Length, source.ByteLength));
        ArrayBufferValue result = new(bytes, maxLength, BufferPrototype);
        source.Detach();
        return result;
    }

    private static DataViewValue CreateView(IReadOnlyList<IValue> args, IFunction target)
    {
        if (Arguments.Get(args, 0) is not ArrayBufferValue buffer)
            throw BinaryData.TypeError("DataView requires an ArrayBuffer or SharedArrayBuffer");
        long offset = BinaryData.ToIndex(Arguments.Get(args, 1), "DataView offset");
        buffer.CheckAttached();
        int initialLength = buffer.ByteLength;
        if (offset > initialLength) throw BinaryData.RangeError("DataView offset exceeds the buffer length");
        long? length = Arguments.IsMissing(args, 2)
            ? buffer.MaxLength is null ? initialLength - offset : null
            : BinaryData.ToIndex(args[2], "DataView length");
        if (offset + length > initialLength) throw BinaryData.RangeError("DataView exceeds the buffer length");
        IValue prototype = PrototypeFrom(target, binary => binary.ViewPrototype);
        buffer.CheckAttached();
        int currentLength = buffer.ByteLength;
        if (offset > currentLength || offset + length > currentLength)
            throw BinaryData.RangeError("DataView exceeds the buffer length");
        return new DataViewValue(buffer, (int)offset, (int?)length, prototype);
    }

    private static IValue TypedFrom(IValue receiver, IReadOnlyList<IValue> args)
    {
        IFunction constructor = CallOperations.RequireConstructor(receiver);
        IFunction? map = Arguments.IsMissing(args, 1) ? null : Arguments.Function(args, 1, "TypedArray.from");
        IValue thisArg = Arguments.Get(args, 2);
        IValue source = Conversions.ToObject(Arguments.Get(args, 0));
        if (BinaryData.IterableItems(source) is List<IValue> values)
            return CreateTypedArray(constructor, values, map, thisArg);
        int length = BinaryData.ArrayLikeLength(source);
        TypedArrayValue result = AllocateTypedArray(constructor, length);
        for (int index = 0; index < length; index++)
        {
            IValue value = BinaryData.ArrayLikeItem(source, index);
            result.SetElement(index, map is null ? value : map.Call(thisArg, [value, new IntegerValue(index)]));
        }
        return result;
    }

    private static TypedArrayValue CreateTypedArray(IValue receiver, IReadOnlyList<IValue> values,
        IFunction? map = null, IValue? thisArg = null)
    {
        TypedArrayValue result = AllocateTypedArray(CallOperations.RequireConstructor(receiver), values.Count);
        for (int index = 0; index < values.Count; index++)
        {
            IValue value = values[index];
            result.SetElement(index, map is null ? value : map.Call(thisArg!, [value, new IntegerValue(index)]));
        }
        return result;
    }

    internal static TypedArrayValue AllocateTypedArray(IFunction constructor, int length) =>
        CallOperations.Construct(constructor, [new IntegerValue(length)], constructor) is TypedArrayValue result &&
            !result.IsOutOfBounds && result.Length >= length ? result :
            throw BinaryData.TypeError("The constructor did not create a suitable typed array");

    private sealed class Constructor : NativeFunction, IConstructor
    {
        private readonly Func<IReadOnlyList<IValue>, IFunction, IValue> construct;

        internal Constructor(string name, int arity, Realm realm, ObjectValue prototype,
            Func<IReadOnlyList<IValue>, IFunction, IValue> construct)
            : base(name, (_, _) =>
            {
                using IDisposable scope = realm.Enter();
                throw BinaryData.TypeError($"{name} must be called with new");
            })
        {
            Arity = arity;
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

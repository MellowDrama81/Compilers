using System.Globalization;
using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values;

public partial class ListValue
{
    private static readonly StringValue lengthKey = new("length");
    private Dictionary<uint, PropertyDescriptor>? elements;
    private ObjectValue? namedProperties;
    private uint minimumLength;
    private bool lengthWritable = true;
    private readonly IValue? originalPrototype;
    private IValue? prototype;

    internal bool IsExotic => originalPrototype is not null || Realm.Current.IsStandards;
    internal uint ArrayLength => Math.Max(minimumLength, (uint)values.Count);
    internal IValue ArrayPrototype
    {
        get => prototype ?? originalPrototype ?? Realm.Current.ArrayIntrinsicPrototype;
        set => prototype = value;
    }

    internal static ListValue CreateSparse(uint length) => new() { minimumLength = length };

    private static StringValue IndexKey(uint index) => new(index.ToString(CultureInfo.InvariantCulture));

    internal IEnumerable<uint> OwnArrayIndices => elements is null
        ? OwnIndices.Select(index => (uint)index)
        : OwnIndices.Select(index => (uint)index).Concat(elements.Keys).Order();

    internal IEnumerable<IValue> ArrayOwnKeys(bool includeHidden)
    {
        foreach (uint index in OwnArrayIndices)
        {
            IValue key = IndexKey(index);
            if (includeHidden || ArrayDescriptor(key)?.Enumerable == true) yield return key;
        }
        if (includeHidden) yield return lengthKey;
        IEnumerable<IValue> names = (Extra?.Keys.Select(name => (IValue)new StringValue(name)) ?? [])
            .Concat(namedProperties?.AllOwnKeys.Select(entry => entry.Key) ?? []).Distinct();
        foreach (IValue key in names.OrderBy(key => key is SymbolValue))
            if (includeHidden || key is not SymbolValue && ArrayDescriptor(key)?.Enumerable == true) yield return key;
    }

    private static IValue CanonicalKey(IValue key) => key is StringValue or SymbolValue ? key : ObjectOperations.ToPropertyKey(key);

    private PropertyDescriptor? ArrayDescriptor(IValue key)
    {
        key = CanonicalKey(key);
        if (lengthKey.Equals(key)) return new(false, false, new IntegerValue(ArrayLength), lengthWritable && Integrity < ListIntegrity.Frozen);
        PropertyDescriptor? descriptor;
        uint index = ObjectOperations.ArrayIndex(key);
        if (index != uint.MaxValue)
            descriptor = elements?.TryGetValue(index, out PropertyDescriptor element) == true
                ? element : HasDenseIndex(index) ? new PropertyDescriptor(true, true, values[(int)index], true) : null;
        else
        {
            descriptor = namedProperties?.GetOwnDescriptor(key);
            if (descriptor is null && key is StringValue text && Extra?.TryGetValue(text.Value, out IValue? value) == true)
                descriptor = new PropertyDescriptor(true, true, value, true);
        }
        if (descriptor is not PropertyDescriptor current || Integrity < ListIntegrity.Sealed) return descriptor;
        return current with { Configurable = false, Writable = current.IsData && Integrity == ListIntegrity.Frozen ? false : current.Writable };
    }

    internal IValue Get(IValue key, IValue receiver)
    {
        key = CanonicalKey(key);
        PropertyDescriptor? descriptor = ArrayDescriptor(key);
        if (descriptor is PropertyDescriptor own)
            return own.IsAccessor ? (own.Get as IFunction)?.Call(receiver, []) ?? UndefinedValue.Instance : own.Value!;
        return PropertyAccess.IsObject(ArrayPrototype) ? PropertyAccess.Get(ArrayPrototype, key, receiver) : UndefinedValue.Instance;
    }

    internal bool TrySet(IValue key, IValue value, IValue receiver)
    {
        key = CanonicalKey(key);
        PropertyDescriptor? descriptor = ArrayDescriptor(key);
        if (descriptor is null && PropertyAccess.IsObject(ArrayPrototype))
            return ObjectOperations.Set(ArrayPrototype, key, value, receiver);
        if (descriptor is { IsAccessor: true })
        {
            if (descriptor.Value.Set is not IFunction setter) return false;
            setter.Call(receiver, [value]);
            return true;
        }
        return descriptor?.Writable != false && ObjectOperations.SetReceiverData(receiver, key, value);
    }

    internal bool TryDefine(IValue key, PropertyDescriptor descriptor)
    {
        key = CanonicalKey(key);
        if (lengthKey.Equals(key)) return TryDefineLength(descriptor);
        PropertyDescriptor? previous = ArrayDescriptor(key);
        if (!descriptor.IsCompatible(Integrity == ListIntegrity.None, previous)) return false;
        uint index = ObjectOperations.ArrayIndex(key);
        PropertyDescriptor next = descriptor.Complete(previous);
        if (index == uint.MaxValue)
        {
            (namedProperties ??= new ObjectValue(NullValue.Instance)).TryDefineProperty(key, next);
            if (key is StringValue text) Extra?.Remove(text.Value);
            return true;
        }
        if (index >= ArrayLength && (!lengthWritable || Integrity == ListIntegrity.Frozen)) return false;
        if (index <= values.Count && next is { IsData: true, Enumerable: true, Configurable: true, Writable: true })
        {
            if (index == values.Count) values.Add(next.Value!);
            else values[(int)index] = next.Value!;
            elements?.Remove(index);
        }
        else
        {
            if (index < values.Count) values[(int)index] = Hole;
            (elements ??= new())[index] = next;
        }
        if (index >= ArrayLength) minimumLength = index + 1;
        return true;
    }

    internal bool TryDelete(IValue key)
    {
        key = CanonicalKey(key);
        if (ArrayDescriptor(key)?.Configurable == false) return false;
        uint index = ObjectOperations.ArrayIndex(key);
        if (index != uint.MaxValue)
        {
            if (index < values.Count) values[(int)index] = Hole;
            elements?.Remove(index);
        }
        else
        {
            namedProperties?.TryDelete(key);
            if (key is StringValue text) Extra?.Remove(text.Value);
        }
        return true;
    }

    private bool TryDefineLength(PropertyDescriptor descriptor)
    {
        if (descriptor.Value is null)
        {
            if (!descriptor.IsCompatible(true, ArrayDescriptor(lengthKey))) return false;
            if (descriptor.Writable == false) lengthWritable = false;
            return true;
        }
        // The first conversion supplies ToUint32; the second may run different user code.
        double first = Operations.ToArithmetic(descriptor.Value).AsDouble();
        double modulo = double.IsFinite(first) ? Math.Truncate(first) % 4294967296.0 : 0;
        uint requested = (uint)(modulo < 0 ? modulo + 4294967296.0 : modulo);
        double exact = Operations.ToArithmetic(descriptor.Value).AsDouble();
        if (requested != exact) throw new ScriptException(new ErrorValue("RangeError", "Invalid array length"));
        descriptor = descriptor with { Value = new IntegerValue(requested) };
        if (!descriptor.IsCompatible(true, ArrayDescriptor(lengthKey))) return false;

        bool complete = true;
        if (requested < ArrayLength)
        {
            foreach (uint index in OwnArrayIndices.Where(index => index >= requested).OrderDescending().ToArray())
            {
                if (TryDelete(IndexKey(index))) continue;
                requested = index + 1;
                complete = false;
                break;
            }
            if (requested < values.Count) values.RemoveRange((int)requested, values.Count - (int)requested);
        }
        minimumLength = requested;
        if (descriptor.Writable == false) lengthWritable = false;
        return complete;
    }

    private static ScriptException WriteError(IValue key) => new(new ErrorValue("TypeError", $"Cannot assign array property '{key}'"));
}

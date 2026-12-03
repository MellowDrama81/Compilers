using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values;

internal readonly record struct PropertyDescriptor(
    bool? Enumerable = null, bool? Configurable = null, IValue? Value = null, bool? Writable = null,
    IValue? Get = null, IValue? Set = null)
{
    public bool IsAccessor => Get is not null || Set is not null;
    public bool IsData => Value is not null || Writable is not null;

    public static PropertyDescriptor FromObject(IValue value)
    {
        if (!PropertyAccess.IsObject(value)) throw TypeError("Property description must be an object");
        IValue? Read(string field)
        {
            StringValue key = new(field);
            return Operations.In(key, value) ? PropertyAccess.Get(value, key, value) : null;
        }

        bool? enumerable = Read("enumerable")?.AsBool();
        bool? configurable = Read("configurable")?.AsBool();
        IValue? item = Read("value");
        bool? writable = Read("writable")?.AsBool();
        IValue? getter = Read("get");
        if (getter is not (null or IFunction or UndefinedValue)) throw TypeError("Property getter must be callable");
        IValue? setter = Read("set");
        if (setter is not (null or IFunction or UndefinedValue)) throw TypeError("Property setter must be callable");

        PropertyDescriptor descriptor = new(enumerable, configurable, item, writable, getter, setter);
        if (descriptor.IsAccessor && descriptor.IsData)
            throw TypeError("A property descriptor can't have both a value or writable and a get or set");
        return descriptor;
    }

    public bool IsCompatible(bool extensible, PropertyDescriptor? current)
    {
        if (current is not PropertyDescriptor previous) return extensible;
        if (previous.Configurable == true) return true;
        if (Configurable == true || Enumerable.HasValue && Enumerable != previous.Enumerable) return false;
        if (IsAccessor && previous.IsData || IsData && previous.IsAccessor) return false;
        if (previous.IsAccessor)
            return (Get is null || Operations.SameValue(Get, previous.Get!)) &&
                (Set is null || Operations.SameValue(Set, previous.Set!));
        return previous.Writable == true ||
            (Writable != true && (Value is null || Operations.SameValue(Value, previous.Value!)));
    }

    public PropertyDescriptor Complete(PropertyDescriptor? current = null)
    {
        bool enumerable = Enumerable ?? current?.Enumerable ?? false;
        bool configurable = Configurable ?? current?.Configurable ?? false;
        return IsAccessor || !IsData && current?.IsAccessor == true
            ? new PropertyDescriptor(enumerable, configurable, Get: Get ?? current?.Get ?? UndefinedValue.Instance,
                Set: Set ?? current?.Set ?? UndefinedValue.Instance)
            : new PropertyDescriptor(enumerable, configurable, Value ?? current?.Value ?? UndefinedValue.Instance,
                Writable ?? current?.Writable ?? false);
    }

    public ObjectValue ToObject()
    {
        ObjectValue result = Realm.NewObject();
        if (Value is not null) result.DefineOwn(new StringValue("value"), Value);
        if (Writable is bool writable) result.DefineOwn(new StringValue("writable"), BooleanValue.From(writable));
        if (Get is not null) result.DefineOwn(new StringValue("get"), Get);
        if (Set is not null) result.DefineOwn(new StringValue("set"), Set);
        if (Enumerable is bool enumerable) result.DefineOwn(new StringValue("enumerable"), BooleanValue.From(enumerable));
        if (Configurable is bool configurable) result.DefineOwn(new StringValue("configurable"), BooleanValue.From(configurable));
        return result;
    }

    private static ScriptException TypeError(string message) => new(new ErrorValue("TypeError", message));
}

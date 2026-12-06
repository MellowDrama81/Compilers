using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Runtime;

internal sealed class Reference
{
    private readonly EnvironmentRecord? environment;
    private readonly ObjectValue? global;
    private readonly IValue? target;
    private readonly IValue? key;
    private IValue? propertyKey;
    private readonly IValue? receiver;
    private readonly bool strict;

    public Reference(EnvironmentRecord? environment, string name, ObjectValue global, bool strict)
    {
        this.environment = environment;
        Name = name;
        this.global = global;
        this.strict = strict;
    }

    private Reference(IValue target, IValue key, IValue? receiver, bool strict)
    {
        this.target = target;
        this.key = key;
        this.receiver = receiver;
        this.strict = strict;
    }

    public static Reference Property(IValue target, IValue key, bool strict) => new(target, key, null, strict);

    public static Reference SuperProperty(IValue target, IValue key, IValue receiver, bool strict) =>
        new(target, key, receiver, strict);

    public string? Name { get; }
    public bool IsUnresolvable => target is null && environment is null;
    public IValue ThisValue => receiver ?? target ?? environment?.WithBaseObject ?? UndefinedValue.Instance;

    public IValue Get()
    {
        if (target is not null)
        {
            CheckTarget();
            if (key is PrivateName name) return PrivateElements.Get(target, name);
            return PropertyAccess.Get(target, PropertyKey(), ThisValue);
        }
        return environment?.Get(Name!, strict) ?? throw new UndeclaredException(Name!);
    }

    public void Set(IValue value)
    {
        if (target is not null)
        {
            CheckTarget();
            if (key is PrivateName name)
            {
                PrivateElements.Set(target, name, value);
                return;
            }
            IValue property = PropertyKey();
            if (!ObjectOperations.Set(Conversions.ToObject(target), property, value, ThisValue) && strict)
                throw EnvironmentRecord.Error("TypeError", $"Cannot assign property '{property}'");
        }
        else if (environment is not null) environment.Set(Name!, value, strict);
        else if (strict) throw new UndeclaredException(Name!);
        else global!.TrySet(new StringValue(Name!), value, global);
    }

    public bool Delete()
    {
        if (target is null) return environment?.Delete(Name!) ?? true;
        if (receiver is not null) throw EnvironmentRecord.Error("ReferenceError", "Cannot delete a super property");
        CheckTarget();
        IValue property = PropertyKey();
        bool deleted = ObjectOperations.Delete(Conversions.ToObject(target), property);
        if (!deleted && strict) throw EnvironmentRecord.Error("TypeError", $"Cannot delete property '{property}'");
        return deleted;
    }

    private IValue PropertyKey() => propertyKey ??= ObjectOperations.ToPropertyKey(key!);

    private void CheckTarget()
    {
        if (Operations.IsNullish(target!))
            throw EnvironmentRecord.Error("TypeError", $"Cannot access property of {target}");
    }
}

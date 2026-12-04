using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Runtime;

internal class EnvironmentRecord(EnvironmentRecord? outer)
{
    public EnvironmentRecord? Outer { get; } = outer;

    private readonly Dictionary<string, Binding> bindings = new(StringComparer.Ordinal);

    public static Reference Resolve(EnvironmentRecord start, string name, ObjectValue global, bool strict)
    {
        for (EnvironmentRecord? scope = start; scope is not null; scope = scope.Outer)
            if (scope.HasBinding(name)) return new Reference(scope, name, global, strict);
        return new Reference(null, name, global, strict);
    }

    public bool HasOwnBinding(string name) => bindings.ContainsKey(name);
    public IEnumerable<string> OwnBindingNames => bindings.Keys;

    public IEnumerable<string> PrivateNames()
    {
        for (EnvironmentRecord? scope = this; scope is not null; scope = scope.Outer)
            foreach (string name in scope.bindings.Keys)
                if (name.StartsWith('#')) yield return name[1..];
    }
    public virtual bool HasBinding(string name) => HasOwnBinding(name);
    public virtual IValue WithBaseObject => UndefinedValue.Instance;
    public bool IsCatchEnvironment { get; init; }

    public void CreateLexical(string name, bool mutable, bool strictImmutable = true) =>
        bindings.Add(name, new Binding(mutable, null, strictImmutable: strictImmutable));

    public virtual void CreateVar(string name, IValue initialValue, bool deletable = false) =>
        bindings.TryAdd(name, new Binding(true, initialValue, deletable));

    public void Initialize(string name, IValue value) => bindings[name].Value = value;

    public virtual IValue Get(string name, bool strict = false) => bindings[name].Value ?? throw Uninitialized(name);

    public virtual void Set(string name, IValue value, bool strict)
    {
        if (!bindings.TryGetValue(name, out Binding? binding))
        {
            if (strict) throw new UndeclaredException(name);
            CreateVar(name, value, deletable: true);
            return;
        }
        if (binding.Value is null) throw Uninitialized(name);
        if (!binding.Mutable)
        {
            if (strict || binding.StrictImmutable) throw Error("TypeError", $"Assignment to constant variable '{name}'");
            return;
        }
        binding.Value = value;
    }

    public virtual bool Delete(string name) => bindings[name].Deletable && bindings.Remove(name);

    private static ScriptException Uninitialized(string name) =>
        Error("ReferenceError", $"Cannot access '{name}' before initialization");

    internal static ScriptException Error(string name, string message) => new(new ErrorValue(name, message));

    private sealed class Binding(bool mutable, IValue? value, bool deletable = false, bool strictImmutable = false)
    {
        public bool Mutable { get; } = mutable;
        public IValue? Value { get; set; } = value;
        public bool Deletable { get; } = deletable;
        public bool StrictImmutable { get; } = strictImmutable;
    }
}

internal class ObjectEnvironment(EnvironmentRecord? outer, IValue target, bool withEnvironment = false)
    : EnvironmentRecord(outer)
{
    public override IValue WithBaseObject => withEnvironment ? target : UndefinedValue.Instance;

    public override bool HasBinding(string name)
    {
        StringValue key = new(name);
        if (!Operations.In(key, target)) return false;
        if (!withEnvironment) return true;
        IValue unscopables = target[SymbolValue.Unscopables];
        return !PropertyAccess.IsObject(unscopables) || !unscopables[key].AsBool();
    }

    public override IValue Get(string name, bool strict = false)
    {
        StringValue key = new(name);
        if (Operations.In(key, target)) return PropertyAccess.Get(target, key, target);
        if (strict) throw new UndeclaredException(name);
        return UndefinedValue.Instance;
    }

    public override void Set(string name, IValue value, bool strict)
    {
        StringValue key = new(name);
        if (!Operations.In(key, target) && strict) throw new UndeclaredException(name);
        Reference.Property(target, key, strict).Set(value);
    }

    public override bool Delete(string name) => Reference.Property(target, new StringValue(name), false).Delete();
}

internal sealed class GlobalEnvironment(ObjectValue global) : EnvironmentRecord(null)
{
    private readonly ObjectEnvironment objects = new(null, global);

    public override bool HasBinding(string name) => HasOwnBinding(name) || objects.HasBinding(name);

    public override IValue Get(string name, bool strict = false) =>
        HasOwnBinding(name) ? base.Get(name, strict) : objects.Get(name, strict);

    public override void Set(string name, IValue value, bool strict)
    {
        if (HasOwnBinding(name)) base.Set(name, value, strict);
        else objects.Set(name, value, strict);
    }

    public override bool Delete(string name) => HasOwnBinding(name) ? base.Delete(name) : DeleteVar(name);

    public void ValidateLexical(string name)
    {
        StringValue key = new(name);
        if (HasOwnBinding(name) || global.HasOwn(key) && !global.IsConfigurable(key))
            throw Error("SyntaxError", $"Conflicting global declaration '{name}'");
    }

    public void ValidateVar(string name, bool function)
    {
        if (HasOwnBinding(name)) throw Error("SyntaxError", $"Conflicting global declaration '{name}'");
        StringValue key = new(name);
        bool allowed = function ? global.CanDeclareGlobalFunction(key) : CanCreateVar(name);
        if (!allowed) throw Error("TypeError", $"Cannot declare global '{name}'");
    }

    public bool CanCreateVar(string name) =>
        !HasOwnBinding(name) && (global.HasOwn(new StringValue(name)) || global.IsExtensible);

    public override void CreateVar(string name, IValue initialValue, bool deletable = false)
    {
        StringValue key = new(name);
        if (!global.HasOwn(key))
            global.DefineDataProperty(key, initialValue, writable: true, enumerable: true, configurable: deletable);
    }

    public void CreateFunction(string name, IFunction function, bool deletable)
    {
        StringValue key = new(name);
        if (!global.HasOwn(key) || global.IsConfigurable(key))
            global.DefineDataProperty(key, function, writable: true, enumerable: true, configurable: deletable);
        else
            global.TrySet(key, function, global);
    }

    public bool DeleteVar(string name)
    {
        return global.TryDelete(new StringValue(name));
    }
}

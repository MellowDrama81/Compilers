using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;

namespace Mellow.EcmaScript.Values;

/// <summary>A constructed promise and the resolving functions supplied by its constructor.</summary>
internal sealed record PromiseCapability(IValue Promise, IFunction Resolve, IFunction Reject)
{
    private static readonly StringValue constructorKey = new("constructor");
    private static readonly StringValue thenKey = new("then");

    public static PromiseCapability Create(IValue constructor)
    {
        IFunction factory = CallOperations.RequireConstructor(constructor);
        IValue resolve = UndefinedValue.Instance;
        IValue reject = UndefinedValue.Instance;
        NativeFunction executor = new("", (_, args) =>
        {
            if (resolve is not UndefinedValue || reject is not UndefinedValue)
                throw EnvironmentRecord.Error("TypeError", "The promise executor has already been initialized");
            resolve = Arguments.Get(args, 0);
            reject = Arguments.Get(args, 1);
            return UndefinedValue.Instance;
        }) { Arity = 2 };
        IValue promise = CallOperations.Construct(factory, [executor], factory);
        if (resolve is not IFunction resolveFunction || reject is not IFunction rejectFunction)
            throw EnvironmentRecord.Error("TypeError", "Promise resolve and reject must be callable");
        return new(promise, resolveFunction, rejectFunction);
    }

    public void Fulfill(IValue value) => Resolve.Call(UndefinedValue.Instance, [value]);
    public void Fail(IValue value) => Reject.Call(UndefinedValue.Instance, [value]);

    public static IValue ResolveWith(IValue constructor, IValue value)
    {
        if (!PropertyAccess.IsObject(constructor))
            throw EnvironmentRecord.Error("TypeError", "Promise.resolve requires an object receiver");
        if (value is PromiseValue && ReferenceEquals(PropertyAccess.Get(value, constructorKey, value), constructor))
            return value;
        PromiseCapability capability = Create(constructor);
        capability.Fulfill(value);
        return capability.Promise;
    }

    public static IValue SpeciesConstructor(IValue promise, IFunction fallback)
    {
        IValue constructor = PropertyAccess.Get(promise, constructorKey, promise);
        if (constructor is UndefinedValue) return fallback;
        if (!PropertyAccess.IsObject(constructor))
            throw EnvironmentRecord.Error("TypeError", "A promise's constructor must be an object");
        IValue species = PropertyAccess.Get(constructor, SymbolValue.Species, constructor);
        return species is NullValue or UndefinedValue ? fallback : CallOperations.RequireConstructor(species);
    }

    public static IValue InvokeThen(IValue value, params IValue[] arguments)
    {
        IValue target = Conversions.ToObject(value);
        if (PropertyAccess.Get(target, thenKey, value) is not IFunction then)
            throw EnvironmentRecord.Error("TypeError", "The then method is not callable");
        return then.Call(value, arguments);
    }
}

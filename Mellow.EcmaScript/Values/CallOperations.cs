using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values;

internal interface IRealmFunction
{
    Realm Realm { get; }
}

// A class, so the interpreter's Completion stays small: completions are on the stack for every nested statement.
internal sealed record FunctionInvocation(IFunction Function, IValue Receiver, IReadOnlyList<IValue> Arguments)
{
    public IValue Call() => Function.Call(Receiver, Arguments);
}

internal static class CallOperations
{
    internal static Realm RealmOf(IFunction function) => function switch
    {
        IRealmFunction owned => owned.Realm,
        NativeFunction { FunctionRealm: { } owner } => owner,
        BoundFunction bound => RealmOf(bound.Target),
        FunctionProxyValue proxy => RealmOf((IFunction)proxy.Target),
        _ => Realm.Current,
    };

    public static bool IsConstructor(IValue value) => value switch
    {
        BoundFunction bound => IsConstructor(bound.Target),
        FunctionProxyValue proxy => proxy.IsConstructible,
        FunctionValue function => function.Mode == FunctionMode.Normal &&
            function.Kind is FunctionKind.Normal or FunctionKind.Class,
        NativeFunction { Name: "BigInt" or "Symbol" } when !Realm.Current.IsStandards => false,
        IConstructor => true,
        NativeFunction native => native.IsRealmConstructor || Globals.IsNativeConstructor(native),
        _ => false,
    };

    public static IFunction RequireConstructor(IValue value) => IsConstructor(value) ? (IFunction)value
        : throw new ScriptException(new ErrorValue("TypeError", "The value is not a constructor"));

    internal static IFunction SpeciesConstructor(IValue value, IFunction fallback)
    {
        IValue constructor = PropertyAccess.Get(value, new StringValue("constructor"), value);
        if (constructor is UndefinedValue) return fallback;
        if (!PropertyAccess.IsObject(constructor))
            throw new ScriptException(new ErrorValue("TypeError", "The constructor must be an object"));
        IValue species = PropertyAccess.Get(constructor, SymbolValue.Species, constructor);
        return Operations.IsNullish(species) ? fallback : RequireConstructor(species);
    }

    public static IValue Construct(IFunction constructor, IReadOnlyList<IValue> arguments, IFunction newTarget)
    {
        if (constructor is IConstructor constructible) return constructible.Construct(arguments, newTarget);
        if (constructor is NativeFunction { Name: "Object", IsRealmConstructor: true } && !ReferenceEquals(constructor, newTarget))
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            return new ObjectValue(PropertyAccess.IsObject(prototype) ? prototype : RealmOf(newTarget).ObjectPrototype);
        }
        if (constructor is NativeFunction { Name: "String" } && Arguments.Get(arguments, 0) is SymbolValue)
            throw new ScriptException(new ErrorValue("TypeError", "Cannot convert a Symbol value to a string"));
        IValue value = constructor.Call(UndefinedValue.Instance, arguments);
        if (constructor is NativeFunction { Name: "Array" } && value is ListValue list)
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            list.ArrayPrototype = PropertyAccess.IsObject(prototype) ? prototype : RealmOf(newTarget).ArrayIntrinsicPrototype;
        }
        if (constructor is NativeFunction { Name: "RegExp" } && value is RegexValue regex)
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            if (PropertyAccess.IsObject(prototype)) regex.OwnPropertyStore.Prototype = prototype;
        }
        if (value is TypedArrayValue typed && typed.IsExotic)
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            if (PropertyAccess.IsObject(prototype)) typed.OwnPropertyStore.Prototype = prototype;
        }
        if (constructor is NativeFunction { Name: "String" or "Number" or "Boolean" } primitive)
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            if (!PropertyAccess.IsObject(prototype))
            {
                Realm realm = RealmOf(newTarget);
                prototype = primitive.Name switch
                {
                    "String" => realm.StringPrototype,
                    "Number" => realm.NumberPrototype,
                    _ => realm.BooleanPrototype,
                };
            }
            return Conversions.ToObject(value, prototype);
        }
        return value;
    }
}

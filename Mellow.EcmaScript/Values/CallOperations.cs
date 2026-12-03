using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values;

internal static class CallOperations
{
    public static bool IsConstructor(IValue value) => value switch
    {
        BoundFunction bound => IsConstructor(bound.Target),
        FunctionProxyValue proxy => proxy.IsConstructible,
        FunctionValue function => function.Mode == FunctionMode.Normal &&
            function.Kind is FunctionKind.Normal or FunctionKind.Class,
        NativeFunction { Name: "BigInt" or "Symbol" } => false,
        IConstructor => true,
        NativeFunction native => Globals.IsNativeConstructor(native),
        _ => false,
    };

    public static IFunction RequireConstructor(IValue value) => IsConstructor(value) ? (IFunction)value
        : throw new ScriptException(new ErrorValue("TypeError", "The value is not a constructor"));

    public static IValue Construct(IFunction constructor, IReadOnlyList<IValue> arguments, IFunction newTarget)
    {
        if (constructor is IConstructor constructible) return constructible.Construct(arguments, newTarget);
        if (constructor is NativeFunction { Name: "String" } && Arguments.Get(arguments, 0) is SymbolValue)
            throw new ScriptException(new ErrorValue("TypeError", "Cannot convert a Symbol value to a string"));
        IValue value = constructor.Call(UndefinedValue.Instance, arguments);
        if (constructor is NativeFunction { Name: "Array" } && value is ListValue list)
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            if (PropertyAccess.IsObject(prototype)) list.ArrayPrototype = prototype;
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
        if (constructor is NativeFunction { Name: "String" or "Number" or "Boolean" })
        {
            IValue prototype = newTarget[new StringValue("prototype")];
            return Conversions.ToObject(value, PropertyAccess.IsObject(prototype) ? prototype : null);
        }
        return value;
    }
}

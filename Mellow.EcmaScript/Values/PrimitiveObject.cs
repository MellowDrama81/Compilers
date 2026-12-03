namespace Mellow.EcmaScript.Values;

internal sealed class PrimitiveObject(IValue prototype, IValue value) : ObjectValue(prototype)
{
    public IValue Value { get; } = value;

    public static IValue Unwrap(IValue value) => value is PrimitiveObject wrapper ? wrapper.Value : value;
}

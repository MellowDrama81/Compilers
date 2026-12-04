using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// <c>Symbol(description?)</c> makes a new, unique symbol. As in JavaScript it can't be used with <c>new</c>.
    /// <c>Symbol.for(key)</c> gives the symbol registered under <c>key</c>, making it the first time, and
    /// <c>Symbol.keyFor(symbol)</c> gives a registered symbol's key. <c>Symbol.iterator</c> is the well-known symbol for
    /// making objects iterable.
    /// </summary>
    internal sealed class SymbolConstructor : NativeFunction, IConstructor
    {
        public static SymbolConstructor Instance { get; } = new SymbolConstructor();

        // Shared by every script, as JavaScript's global registry is shared by every realm.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SymbolValue> registry = new();

        private SymbolConstructor()
            : base("Symbol", (thisValue, args) => new SymbolValue(Arguments.IsMissing(args, 0) ? null : Arguments.Get(args, 0).AsText()), Members())
        {
            InstanceTest = value => value is PrimitiveObject { Value: SymbolValue };
            PrototypeObject = () => Realm.Current.SymbolPrototype;
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget) =>
            throw new ScriptException(new ErrorValue("TypeError", "Symbol is not a constructor"));

        private static IEnumerable<KeyValuePair<string, IValue>> Members() => new[]
        {
            new KeyValuePair<string, IValue>("iterator", SymbolValue.Iterator),
            new KeyValuePair<string, IValue>("toPrimitive", SymbolValue.ToPrimitive),
            new KeyValuePair<string, IValue>("toStringTag", SymbolValue.ToStringTag),
            new KeyValuePair<string, IValue>("hasInstance", SymbolValue.HasInstance),
            new KeyValuePair<string, IValue>("species", SymbolValue.Species),
            new KeyValuePair<string, IValue>("replace", SymbolValue.Replace),
            new KeyValuePair<string, IValue>("match", SymbolValue.Match),
            new KeyValuePair<string, IValue>("matchAll", SymbolValue.MatchAll),
            new KeyValuePair<string, IValue>("search", SymbolValue.Search),
            new KeyValuePair<string, IValue>("split", SymbolValue.Split),
            new KeyValuePair<string, IValue>("isConcatSpreadable", SymbolValue.IsConcatSpreadable),
            new KeyValuePair<string, IValue>("unscopables", SymbolValue.Unscopables),
            new KeyValuePair<string, IValue>("asyncIterator", SymbolValue.AsyncIterator),
            new KeyValuePair<string, IValue>("for", new NativeFunction("for", (thisValue, args) =>
            {
                string key = Arguments.Get(args, 0).AsText();
                return registry.GetOrAdd(key, key => new SymbolValue(key) { RegistryKey = key });
            })),
            new KeyValuePair<string, IValue>("keyFor", new NativeFunction("keyFor", (thisValue, args) =>
                Arguments.Get(args, 0) is SymbolValue symbol
                    ? symbol.RegistryKey is null ? UndefinedValue.Instance : new StringValue(symbol.RegistryKey)
                    : throw new ScriptException(new ErrorValue("TypeError", $"{ValueFormatter.FormatNested(Arguments.Get(args, 0))} is not a symbol")))),
        };
    }

    internal static class TextConversion
    {
        /// <summary>A value as text, as <c>String(value)</c> gives it: unlike implicit conversion, a symbol is allowed.</summary>
        public static string AsText(this IValue value) => value is SymbolValue symbol ? symbol.ToString() : Operators.Operations.AsString(value);
    }
}

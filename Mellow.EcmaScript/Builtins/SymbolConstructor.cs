using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    using Mellow.EcmaScript.Operators;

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

        internal SymbolConstructor(Realm? realm = null)
            : base("Symbol", (_, args) =>
            {
                using IDisposable? scope = realm?.Enter();
                IValue description = Arguments.Get(args, 0);
                return new SymbolValue(description is UndefinedValue ? null : realm is null ? description.AsText() : description.AsString());
            }, Members(realm))
        {
            FunctionRealm = realm;
            InstanceTest = value => value is PrimitiveObject { Value: SymbolValue };
            PrototypeObject = () => (realm ?? Realm.Current).SymbolPrototype;
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            using IDisposable? scope = FunctionRealm?.Enter();
            throw new ScriptException(new ErrorValue("TypeError", "Symbol is not a constructor"));
        }

        private static IEnumerable<KeyValuePair<string, IValue>> Members(Realm? realm) => new[]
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
            Member(realm, "for", args =>
            {
                IValue description = Arguments.Get(args, 0);
                string key = realm is null ? description.AsText() : description.AsString();
                return registry.GetOrAdd(key, key => new SymbolValue(key) { RegistryKey = key });
            }),
            Member(realm, "keyFor", args =>
                Arguments.Get(args, 0) is SymbolValue symbol
                    ? symbol.RegistryKey is null ? UndefinedValue.Instance : new StringValue(symbol.RegistryKey)
                    : throw new ScriptException(new ErrorValue("TypeError", $"{ValueFormatter.FormatNested(Arguments.Get(args, 0))} is not a symbol"))),
        };

        private static KeyValuePair<string, IValue> Member(Realm? realm, string name, Func<IReadOnlyList<IValue>, IValue> invoke)
        {
            NativeFunction method = new(name, (_, args) => invoke(args)) { Arity = 1 };
            return new(name, realm is null ? method : method.InRealm(realm));
        }
    }

    internal static class TextConversion
    {
        /// <summary>A value as text, as <c>String(value)</c> gives it: unlike implicit conversion, a symbol is allowed.</summary>
        public static string AsText(this IValue value) => value is SymbolValue symbol ? symbol.ToString() : Operators.Operations.AsString(value);
    }
}

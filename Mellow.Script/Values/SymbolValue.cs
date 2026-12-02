namespace Mellow.Script.Values
{
    /// <summary>
    /// A symbol: a unique value, usable as a property key that can't clash with any other, made by
    /// <c>Symbol("description")</c>. <c>Symbol.for(key)</c> gives the same symbol for the same key everywhere, and
    /// <c>Symbol.iterator</c> is the key of the method that makes an object iterable.
    /// </summary>
    /// <remarks>
    /// As in JavaScript, symbol-keyed properties aren't listed by <c>Object.keys</c>, <c>for…in</c> or <c>JSON.stringify</c>
    /// (use <c>Object.getOwnPropertySymbols</c>), and a symbol can't be turned into text implicitly (<c>"" + s</c> is a
    /// <c>TypeError</c>), only by <c>String(s)</c> or <c>s.toString()</c>.
    /// </remarks>
    public sealed class SymbolValue : IValue
    {
        private static readonly NativeFunction toStringMethod = new NativeFunction("toString", (thisValue, args) =>
            new StringValue((thisValue as SymbolValue ?? throw new ScriptException(new ErrorValue("TypeError", "toString called on something that isn't a symbol"))).ToString()));

        public SymbolValue(string? description)
        {
            Description = description;
        }

        /// <summary><c>Symbol.iterator</c>: the key of the method that gives an object's iterator.</summary>
        public static SymbolValue Iterator { get; } = new SymbolValue("Symbol.iterator");

        /// <summary>The description it was made with, or <c>null</c>.</summary>
        public string? Description { get; }

        /// <summary>The key it was registered under by <c>Symbol.for</c>, or <c>null</c>.</summary>
        internal string? RegistryKey { get; init; }

        public IValue this[IValue key]
        {
            get => key is StringValue name ? name.Value switch
            {
                "description" => Description is null ? UndefinedValue.Instance : new StringValue(Description),
                "toString" => toStringMethod,
                _ => UndefinedValue.Instance,
            } : UndefinedValue.Instance;
            set { }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override bool Equals(object? obj) => ReferenceEquals(this, obj);

        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

        /// <summary><c>Symbol(description)</c>, as <c>String(symbol)</c> gives.</summary>
        public override string ToString() => $"Symbol({Description})";
    }

    /// <summary>
    /// An iterator over a built-in iterable, as <c>list[Symbol.iterator]()</c> gives: <c>next()</c> gives
    /// <c>{value, done}</c>. It's iterable itself, as JavaScript's iterators are.
    /// </summary>
    public sealed class IteratorValue : IIterable
    {
        private static readonly NativeFunction next = new NativeFunction("next", (thisValue, args) =>
        {
            IteratorValue iterator = thisValue as IteratorValue ?? throw new ScriptException(new ErrorValue("TypeError", "next called on something that isn't an iterator"));
            if (iterator.items is not null && iterator.items.MoveNext()) return GeneratorValue.Result(iterator.items.Current, false);
            iterator.Close();
            return GeneratorValue.Result(UndefinedValue.Instance, true);
        });

        private static readonly NativeFunction returnMethod = new NativeFunction("return", (thisValue, args) =>
        {
            (thisValue as IteratorValue)?.Close();
            return GeneratorValue.Result(Arguments.Get(args, 0), true);
        });

        private IEnumerator<IValue>? items;

        public IteratorValue(IEnumerable<IValue> items)
        {
            this.items = items.GetEnumerator();
        }

        private void Close()
        {
            items?.Dispose();
            items = null;
        }

        public IValue this[IValue key]
        {
            get => key is StringValue name ? name.Value switch
            {
                "next" => next,
                "return" => returnMethod,
                _ => UndefinedValue.Instance,
            } : key == SymbolValue.Iterator ? Iteration.ReturnThis : UndefinedValue.Instance;
            set => throw new Exception("An iterator's properties can't be set");
        }

        public IEnumerable<IValue> Iterate()
        {
            while (items is not null && items.MoveNext()) yield return items.Current;
            Close();
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "[object Iterator]";
    }
}

namespace Mellow.EcmaScript.Values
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
        /// <summary>This symbol's entries in WeakMaps and WeakSets (see <see cref="WeakEntries"/>).</summary>
        internal WeakEntries? WeakCollectionEntries;

        private static readonly NativeFunction toStringMethod = new NativeFunction("toString", (thisValue, args) =>
            new StringValue(RequireSymbol(thisValue).ToString()));

        private static SymbolValue RequireSymbol(IValue value) => PrimitiveObject.Unwrap(value) as SymbolValue ??
            throw new ScriptException(new ErrorValue("TypeError", "Symbol method called on a value without a symbol"));

        internal static void InitializePrototype(Realm realm)
        {
            ObjectValue prototype = realm.SymbolPrototype;
            prototype.DefineOwn(new StringValue("constructor"), Builtins.SymbolConstructor.Instance, enumerable: false);
            prototype.DefineOwn(new StringValue("toString"), toStringMethod.InRealm(realm), enumerable: false);
            prototype.DefineOwn(new StringValue("valueOf"), new NativeFunction("valueOf", (receiver, _) => RequireSymbol(receiver))
                .InRealm(realm), enumerable: false);
            prototype.DefineAccessor(new StringValue("description"), new NativeFunction("get description", (receiver, _) =>
                RequireSymbol(receiver).Description is string description ? new StringValue(description) : UndefinedValue.Instance).InRealm(realm),
                null, enumerable: false);
            NativeFunction toPrimitive = new("[Symbol.toPrimitive]", (receiver, _) => RequireSymbol(receiver)) { Arity = 1 };
            prototype.DefineDataProperty(ToPrimitive, toPrimitive.InRealm(realm), false, false, true);
            prototype.DefineDataProperty(ToStringTag, new StringValue("Symbol"), false, false, true);
        }

        public SymbolValue(string? description)
        {
            Description = description;
        }

        /// <summary><c>Symbol.iterator</c>: the key of the method that gives an object's iterator.</summary>
        public static SymbolValue Iterator { get; } = new SymbolValue("Symbol.iterator");

        /// <summary><c>Symbol.asyncIterator</c>: the key of the method that gives an object's async iterator, for <c>for await</c>.</summary>
        public static SymbolValue AsyncIterator { get; } = new SymbolValue("Symbol.asyncIterator");

        /// <summary><c>Symbol.toPrimitive</c>: the key of the method that converts an object to a primitive, given a hint.</summary>
        public static SymbolValue ToPrimitive { get; } = new SymbolValue("Symbol.toPrimitive");

        /// <summary><c>Symbol.toStringTag</c>: the name <c>Object.prototype.toString</c> gives an object, as in <c>[object Name]</c>.</summary>
        public static SymbolValue ToStringTag { get; } = new SymbolValue("Symbol.toStringTag");

        /// <summary><c>Symbol.hasInstance</c>: the key of the method <c>instanceof</c> calls on its right-hand side.</summary>
        public static SymbolValue HasInstance { get; } = new SymbolValue("Symbol.hasInstance");
        public static SymbolValue Species { get; } = new SymbolValue("Symbol.species");
        public static SymbolValue Replace { get; } = new SymbolValue("Symbol.replace");
        internal static SymbolValue Match { get; } = new("Symbol.match");
        internal static SymbolValue MatchAll { get; } = new("Symbol.matchAll");
        internal static SymbolValue Search { get; } = new("Symbol.search");
        internal static SymbolValue Split { get; } = new("Symbol.split");
        internal static SymbolValue IsConcatSpreadable { get; } = new("Symbol.isConcatSpreadable");

        public static SymbolValue Unscopables { get; } = new SymbolValue("Symbol.unscopables");

        /// <summary>The description it was made with, or <c>null</c>.</summary>
        public string? Description { get; }

        /// <summary>The key it was registered under by <c>Symbol.for</c>, or <c>null</c>.</summary>
        internal string? RegistryKey { get; init; }

        public IValue this[IValue key]
        {
            get => Realm.Current.IsStandards ? Realm.Current.SymbolPrototype.Get(key, this) : key is StringValue name ? name.Value switch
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

    internal enum IteratorKind { Generic, Array, String, Map, Set, RegExpString, Segment }

    /// <summary>
    /// An iterator over a built-in iterable, as <c>list[Symbol.iterator]()</c> gives: <c>next()</c> gives
    /// <c>{value, done}</c>. It's iterable itself, as JavaScript's iterators are.
    /// </summary>
    public sealed class IteratorValue : IIterable
    {
        private static readonly NativeFunction next = new NativeFunction("next", (thisValue, args) =>
        {
            IteratorValue iterator = thisValue as IteratorValue ?? throw new ScriptException(new ErrorValue("TypeError", "next called on something that isn't an iterator"));
            return iterator.Next();
        });

        private static readonly NativeFunction returnMethod = new NativeFunction("return", (thisValue, args) =>
        {
            (thisValue as IteratorValue)?.Close();
            return GeneratorValue.Result(Arguments.Get(args, 0), true);
        });

        private IEnumerator<IValue>? items;
        private Func<IValue?>? step;
        private readonly IteratorKind kind;

        public IteratorValue(IEnumerable<IValue> items) : this(items, IteratorKind.Generic) { }

        internal IteratorValue(IEnumerable<IValue> items, IteratorKind kind)
        {
            this.items = items.GetEnumerator();
            this.kind = kind;
            if (Realm.Current.IsStandards) OwnPropertyStore = new ObjectValue(Realm.Current.BuiltInIteratorPrototype(kind));
        }

        internal IteratorValue(Func<IValue?> step, IteratorKind kind)
        {
            this.step = step;
            this.kind = kind;
            OwnPropertyStore = new ObjectValue(Realm.Current.BuiltInIteratorPrototype(kind));
        }

        internal ObjectValue? OwnPropertyStore { get; }

        internal static void InitializePrototype(ObjectValue prototype, IteratorKind kind, Realm realm)
        {
            NativeFunction advance = new("next", (receiver, _) =>
            {
                using IDisposable scope = realm.Enter();
                if (receiver is not IteratorValue iterator || iterator.kind != kind)
                    throw new ScriptException(new ErrorValue("TypeError", "The iterator has an incompatible receiver"));
                return iterator.Next();
            }) { FunctionRealm = realm };
            prototype.DefineDataProperty(new StringValue("next"), advance, true, false, true);
            if (kind != IteratorKind.Generic)
                prototype.DefineDataProperty(SymbolValue.ToStringTag,
                    new StringValue(kind switch
                    {
                        IteratorKind.RegExpString => "RegExp String Iterator",
                        IteratorKind.Segment => "Segmenter String Iterator",
                        _ => $"{kind} Iterator",
                    }), false, false, true);
        }

        private IValue Next()
        {
            if (Advance() is IValue value) return GeneratorValue.Result(value, false);
            Close();
            return GeneratorValue.Result(UndefinedValue.Instance, true);
        }

        private void Close()
        {
            step = null;
            items?.Dispose();
            items = null;
        }

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this) : key is StringValue name ? name.Value switch
            {
                "next" => next,
                "return" => returnMethod,
                _ => Builtins.IteratorHelpers.Method(name.Value),
            } : key == SymbolValue.Iterator ? Iteration.ReturnThis : key == SymbolValue.ToStringTag ? new StringValue("Iterator") : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore?.TrySet(key, value, this) != true)
                    throw new ScriptException(new ErrorValue("TypeError", "An iterator's property could not be set"));
            }
        }

        public IEnumerable<IValue> Iterate()
        {
            while (Advance() is IValue value) yield return value;
            Close();
        }

        private IValue? Advance() => step is not null ? step() :
            items is not null && items.MoveNext() ? items.Current : null;

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "[object Iterator]";
    }
}

using Mellow.EcmaScript.Builtins;

namespace Mellow.EcmaScript.Values
{
    using Mellow.EcmaScript.Syntax;

    /// <summary>
    /// The built-in prototypes a program sees: <c>Object.prototype</c>, <c>Function.prototype</c>,
    /// <c>Array.prototype</c>, <c>String.prototype</c>, <c>Number.prototype</c> and <c>Boolean.prototype</c>. Lists,
    /// strings and numbers find their methods on these, object literals inherit from <c>Object.prototype</c>, and
    /// functions from <c>Function.prototype</c>, as in JavaScript.
    /// </summary>
    /// <remarks>
    /// <para>Scripts can add to them (<c>Array.prototype.last = function() { ... }</c>), so each program gets its own,
    /// made when it first needs them: one program's additions don't reach another the host runs, or one running at the
    /// same time on another thread. A module shares its importer's, as JavaScript modules share a realm.</para>
    /// <para>Code that runs outside any program, such as a host calling a script function itself, uses a shared realm.</para>
    /// </remarks>
    public sealed class Realm
    {
        [ThreadStatic]
        private static Realm? current;

        private static readonly Lazy<Realm> shared = new Lazy<Realm>(() => new Realm());
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<NativeFunction, ObjectValue> nativeProperties = new();
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<NamespaceValue, ObjectValue> namespaceProperties = new();
        private readonly Dictionary<TypedArrayKind, ObjectValue> typedArrayPrototypes = [];
        private ObjectValue? typedArrayPrototype;
        private StandardsBinaryData? binaryIntrinsics;
        private readonly Dictionary<string, ObjectValue> errorPrototypes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ErrorConstructor> errorConstructors = new(StringComparer.Ordinal);
        private readonly Dictionary<IteratorKind, ObjectValue> iteratorPrototypes = [];

        /// <summary>The realm of the program running on this thread, or the shared one.</summary>
        public static Realm Current => current ?? shared.Value;

        /// <summary>Gives the code that follows a realm of its own, unless it's inside a program that already has one.</summary>
        internal static IDisposable Begin()
        {
            if (current is not null) return NoScope.Instance;
            return new Realm().Enter();
        }

        internal static Realm Create() => new Realm(standards: true);

        internal IDisposable Enter()
        {
            if (ReferenceEquals(current, this)) return NoScope.Instance;
            Realm? previous = current;
            current = this;
            return new Scope(previous);
        }

        private Realm(bool standards = false)
        {
            IsStandards = standards;
            ThrowTypeError = new NativeFunction("", (_, _) =>
            {
                using IDisposable scope = Enter();
                throw new ScriptException(new ErrorValue("TypeError", "Access to this property is restricted"));
            }) { FunctionRealm = this };
            ObjectPrototype = new ObjectValue(UndefinedValue.Instance) { HasImmutablePrototype = standards };
            FunctionPrototype = standards ? new FunctionPrototypeObject(ObjectPrototype) : new ObjectValue(ObjectPrototype);
            ArrayPrototype = new ObjectValue(ObjectPrototype);
            StringPrototype = standards ? new PrimitiveObject(ObjectPrototype, new StringValue("")) : new ObjectValue(ObjectPrototype);
            if (standards) StringPrototype.DefineDataProperty(new StringValue("length"), new IntegerValue(0), false, false, false);
            NumberPrototype = standards ? new PrimitiveObject(ObjectPrototype, new IntegerValue(0)) : new ObjectValue(ObjectPrototype);
            BooleanPrototype = standards ? new PrimitiveObject(ObjectPrototype, BooleanValue.False) : new ObjectValue(ObjectPrototype);
            SymbolPrototype = new ObjectValue(ObjectPrototype);
            BigIntPrototype = new ObjectValue(ObjectPrototype);
            DatePrototype = new ObjectValue(ObjectPrototype);
            RegExpPrototype = new ObjectValue(ObjectPrototype);
            PromisePrototype = new ObjectValue(ObjectPrototype);
            AsyncIteratorPrototype = new ObjectValue(ObjectPrototype);
            IteratorPrototype = new ObjectValue(ObjectPrototype);
            IteratorHelperPrototype = new ObjectValue(IteratorPrototype);
            WrappedIteratorPrototype = new ObjectValue(IteratorPrototype);

            Fill(ObjectPrototype, PrototypeMethods.Object, "Object");
            Fill(FunctionPrototype, PrototypeMethods.Function, "Function");
            Fill(ArrayPrototype, ArrayMethods.Names.Select(name => (NativeFunction)ArrayMethods.Get(name)), "Array");
            ArrayValuesMethod = ArrayPrototype[new StringValue("values")];
            ArrayToStringMethod = ArrayPrototype[new StringValue("toString")];
            ArrayPrototype.DefineOwn(SymbolValue.Iterator,
                standards ? ArrayValuesMethod : Iteration.IteratorMethod, enumerable: false);
            if (standards)
            {
                FunctionPrototype.DefineDataProperty(SymbolValue.HasInstance, PrototypeMethods.HasInstanceMethod.InRealm(this), false, false, false);
                ObjectValue unscopables = new(NullValue.Instance);
                foreach (string name in new[] { "at", "copyWithin", "entries", "fill", "find", "findIndex", "findLast",
                    "findLastIndex", "flat", "flatMap", "includes", "keys", "toReversed", "toSorted", "toSpliced", "values" })
                    unscopables.DefineOwn(new StringValue(name), BooleanValue.True);
                ArrayPrototype.DefineDataProperty(SymbolValue.Unscopables, unscopables, false, false, true);
            }
            ArrayIntrinsicPrototype = standards ? new ListValue(ArrayPrototype, ObjectPrototype) : ArrayPrototype;
            IEnumerable<NativeFunction> stringMethods = StringMethods.Names.Select(name => (NativeFunction)StringMethods.Get(name));
            Fill(StringPrototype, stringMethods, "String");
            if (standards)
            {
                foreach (NativeFunction method in StringMethods.LegacyMethods())
                    StringPrototype.DefineOwn(new StringValue(method.Name), method.InRealm(this), enumerable: false);
                StringPrototype.DefineOwn(new StringValue("trimLeft"), StringPrototype[new StringValue("trimStart")], enumerable: false);
                StringPrototype.DefineOwn(new StringValue("trimRight"), StringPrototype[new StringValue("trimEnd")], enumerable: false);
            }
            StringPrototype.DefineOwn(SymbolValue.Iterator,
                standards ? Iteration.StringIterator(this) : Iteration.IteratorMethod, enumerable: false);
            Fill(NumberPrototype, NumberMethods.Names.Select(name => (NativeFunction)NumberMethods.Get(name)), "Number");
            Fill(BooleanPrototype, PrototypeMethods.Boolean, "Boolean");
            if (standards)
            {
                AsyncIteratorPrototype.DefineOwn(SymbolValue.AsyncIterator,
                    new NativeFunction("[Symbol.asyncIterator]", (receiver, _) => receiver) { FunctionRealm = this }, enumerable: false);
                SymbolValue.InitializePrototype(this);
                BigIntValue.InitializePrototype(this);
                IntrinsicRegExpConstructor = new StandardsRegExp(this);
            }
            Global = new GlobalObject(this);
        }

        /// <summary><c>globalThis</c>.</summary>
        public GlobalObject Global { get; }

        public ObjectValue ObjectPrototype { get; }
        public ObjectValue FunctionPrototype { get; }
        internal NativeFunction ThrowTypeError { get; }
        public ObjectValue ArrayPrototype { get; }
        internal IValue ArrayValuesMethod { get; }
        internal IValue ArrayToStringMethod { get; }
        internal IValue ArrayIntrinsicPrototype { get; }
        internal IFunction? IntrinsicArrayConstructor { get; set; }

        internal ObjectValue NativeProperties(NativeFunction function) =>
            function.FunctionRealm is { } owner && !ReferenceEquals(owner, this) ? owner.NativeProperties(function) :
                nativeProperties.GetValue(function, native => native.CreateProperties(this));
        internal ObjectValue NamespaceProperties(NamespaceValue value) =>
            namespaceProperties.GetValue(value, space => space.CreateProperties(this));
        public ObjectValue StringPrototype { get; }
        public ObjectValue NumberPrototype { get; }
        public ObjectValue BooleanPrototype { get; }
        internal ObjectValue SymbolPrototype { get; }
        internal ObjectValue BigIntPrototype { get; }
        internal ObjectValue DatePrototype { get; }
        internal ObjectValue RegExpPrototype { get; }
        internal StandardsCollections Collections => collections ??= new StandardsCollections(this);
        private StandardsCollections? collections;
        internal StandardsRegExp? IntrinsicRegExpConstructor { get; }
        internal ObjectValue PromisePrototype { get; }
        internal ObjectValue AsyncIteratorPrototype { get; }
        internal ObjectValue IteratorPrototype { get; }
        internal ObjectValue IteratorHelperPrototype { get; }
        internal ObjectValue WrappedIteratorPrototype { get; }
        internal ObjectValue BuiltInIteratorPrototype(IteratorKind kind)
        {
            if (!iteratorPrototypes.TryGetValue(kind, out ObjectValue? prototype))
            {
                prototype = new ObjectValue(IteratorPrototype);
                IteratorValue.InitializePrototype(prototype, kind, this);
                iteratorPrototypes.Add(kind, prototype);
            }
            return prototype;
        }
        internal IFunction? IntrinsicPromiseConstructor { get; set; }
        internal Dictionary<FunctionFlavor, ObjectValue> ResumableFunctionPrototypes { get; } = [];
        internal Dictionary<string, ObjectValue> IntlPrototypes { get; } = new(StringComparer.Ordinal);
        internal SymbolValue IntlFallbackSymbol { get; } = new("IntlLegacyConstructedSymbol");
        internal StandardsBinaryData BinaryIntrinsics => binaryIntrinsics ??= new StandardsBinaryData(this);

        internal ObjectValue TypedArrayPrototype(TypedArrayKind kind)
        {
            if (IsStandards) return BinaryIntrinsics.TypedPrototype(kind);
            if (typedArrayPrototypes.TryGetValue(kind, out ObjectValue? prototype)) return prototype;
            if (typedArrayPrototype is null)
            {
                typedArrayPrototype = new ObjectValue(ObjectPrototype);
                TypedArrayValue.InitializePrototype(typedArrayPrototype);
            }
            prototype = new ObjectValue(typedArrayPrototype);
            prototype.DefineOwn(new StringValue("constructor"), BinaryData.ConstructorFor(kind), enumerable: false);
            prototype.DefineDataProperty(new StringValue("BYTES_PER_ELEMENT"), new IntegerValue(BinaryData.Size(kind)), false, false, false);
            typedArrayPrototypes.Add(kind, prototype);
            return prototype;
        }

        internal ObjectValue ErrorPrototype(string name)
        {
            if (errorPrototypes.TryGetValue(name, out ObjectValue? prototype)) return prototype;
            if (name != "AggregateError" && Globals.Get(name) is not ErrorConstructor) return ErrorPrototype("Error");
            prototype = new ObjectValue(name == "Error" ? ObjectPrototype : ErrorPrototype("Error"));
            ErrorValue.InitializePrototype(prototype, name, ErrorIntrinsic(name), this);
            errorPrototypes.Add(name, prototype);
            return prototype;
        }

        internal ErrorConstructor ErrorIntrinsic(string name)
        {
            if (!errorConstructors.TryGetValue(name, out ErrorConstructor? constructor))
            {
                constructor = new ErrorConstructor(name, this);
                errorConstructors.Add(name, constructor);
            }
            return constructor;
        }

        internal bool IsStandards { get; }

        private sealed class FunctionPrototypeObject(IValue prototype) : ObjectValue(prototype), IFunction
        {
            public IValue Call(IValue thisValue, IEnumerable<IValue> arguments) => UndefinedValue.Instance;
            public override string ToString() => "function () { [native code] }";
        }

        /// <summary>A new object with <c>Object.prototype</c> as its prototype, as an object literal makes.</summary>
        public static ObjectValue NewObject() => new ObjectValue(Current.ObjectPrototype);

        /// <summary>Puts the methods on a prototype, hidden from listings as built-in methods are, with its <c>constructor</c>.</summary>
        private void Fill(ObjectValue prototype, IEnumerable<NativeFunction> methods, string constructor)
        {
            foreach (NativeFunction method in methods)
                prototype.DefineOwn(new StringValue(method.Name), IsStandards ? method.InRealm(this) : method, enumerable: false);
            if (Globals.Get(constructor) is IValue global and not UndefinedValue)
                prototype.DefineOwn(new StringValue("constructor"), global, enumerable: false);
        }

        private sealed class Scope(Realm? previous) : IDisposable
        {
            private bool disposed;

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                current = previous;
            }
        }

        private sealed class NoScope : IDisposable
        {
            public static NoScope Instance { get; } = new NoScope();
            public void Dispose() { }
        }
    }
}

using Mellow.EcmaScript.Builtins;

namespace Mellow.EcmaScript.Values
{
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

        /// <summary>The realm of the program running on this thread, or the shared one.</summary>
        public static Realm Current => current ?? shared.Value;

        /// <summary>Gives the code that follows a realm of its own, unless it's inside a program that already has one.</summary>
        internal static IDisposable Begin()
        {
            if (current is not null) return NoScope.Instance;
            current = new Realm();
            return new Scope();
        }

        private Realm()
        {
            ObjectPrototype = new ObjectValue(UndefinedValue.Instance);
            FunctionPrototype = new ObjectValue(ObjectPrototype);
            ArrayPrototype = new ObjectValue(ObjectPrototype);
            StringPrototype = new ObjectValue(ObjectPrototype);
            NumberPrototype = new ObjectValue(ObjectPrototype);
            BooleanPrototype = new ObjectValue(ObjectPrototype);

            Fill(ObjectPrototype, PrototypeMethods.Object, "Object");
            Fill(FunctionPrototype, PrototypeMethods.Function, "Function");
            Fill(ArrayPrototype, ArrayMethods.Names.Select(name => (NativeFunction)ArrayMethods.Get(name)), "Array");
            ArrayPrototype.DefineOwn(SymbolValue.Iterator, Iteration.IteratorMethod, enumerable: false);
            Fill(StringPrototype, StringMethods.Names.Select(name => (NativeFunction)StringMethods.Get(name)), "String");
            StringPrototype.DefineOwn(SymbolValue.Iterator, Iteration.IteratorMethod, enumerable: false);
            Fill(NumberPrototype, NumberMethods.Names.Select(name => (NativeFunction)NumberMethods.Get(name)), "Number");
            Fill(BooleanPrototype, PrototypeMethods.Boolean, "Boolean");
            Global = new GlobalObject(this);
        }

        /// <summary><c>globalThis</c>.</summary>
        public GlobalObject Global { get; }

        public ObjectValue ObjectPrototype { get; }
        public ObjectValue FunctionPrototype { get; }
        public ObjectValue ArrayPrototype { get; }
        public ObjectValue StringPrototype { get; }
        public ObjectValue NumberPrototype { get; }
        public ObjectValue BooleanPrototype { get; }

        /// <summary>A new object with <c>Object.prototype</c> as its prototype, as an object literal makes.</summary>
        public static ObjectValue NewObject() => new ObjectValue(Current.ObjectPrototype);

        /// <summary>Puts the methods on a prototype, hidden from listings as built-in methods are, with its <c>constructor</c>.</summary>
        private static void Fill(ObjectValue prototype, IEnumerable<NativeFunction> methods, string constructor)
        {
            foreach (NativeFunction method in methods) prototype.DefineOwn(new StringValue(method.Name), method, enumerable: false);
            if (Globals.Get(constructor) is IValue global and not UndefinedValue)
                prototype.DefineOwn(new StringValue("constructor"), global, enumerable: false);
        }

        private sealed class Scope : IDisposable
        {
            private bool disposed;

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                current = null;
            }
        }

        private sealed class NoScope : IDisposable
        {
            public static NoScope Instance { get; } = new NoScope();
            public void Dispose() { }
        }
    }
}

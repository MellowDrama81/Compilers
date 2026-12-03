using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// <c>eval(code)</c> and <c>Function(...params, body)</c>, which run text as code. They're off unless the host turns
    /// them on with <see cref="Interpreter.AllowEval"/>, since they let a script run code it builds itself.
    /// </summary>
    internal static class Evaluation
    {
        private static readonly AsyncLocal<bool> allowed = new AsyncLocal<bool>();

        public static bool Allowed => allowed.Value;

        public static IDisposable Allow()
        {
            bool previous = allowed.Value;
            allowed.Value = true;
            return new Scope(() => allowed.Value = previous);
        }

        internal static void Check(string what)
        {
            if (!allowed.Value)
                throw new ScriptException(new ErrorValue("EvalError", $"{what} is turned off; the host can turn it on with Interpreter.AllowEval()"));
        }

        /// <summary>
        /// The global <c>eval</c>. Called as <c>eval(code)</c> it's a direct eval, which <see cref="Call"/> runs in the
        /// caller's scope (see <see cref="Direct"/>); called any other way (<c>const e = eval; e(code)</c>), it runs the
        /// code in a scope of its own, as JavaScript's indirect eval runs it in the global scope.
        /// </summary>
        public static NativeFunction Eval { get; } = new NativeFunction("eval", (thisValue, args) => Run(new Context(), Arguments.Get(args, 0)));

        /// <summary>
        /// <c>eval(code)</c> written as a call: runs the code in a scope inside <paramref name="context"/>, so it can use
        /// and change the variables there. As in JavaScript, it gives the value of the code's last expression statement,
        /// and a value that isn't a string is given back as it is.
        /// </summary>
        public static IValue Direct(Context context, IReadOnlyList<IValue> args) => Run(new Context(context), Arguments.Get(args, 0));

        private static IValue Run(Context scope, IValue code)
        {
            Check("eval");
            if (code is not StringValue text) return code;

            Block program = Interpreter.Parse(text.Value);

            // The value of the last expression statement is the result, as if it were returned.
            IReadOnlyList<IBlock> statements = program.Children.ToArray();
            if (statements.Count > 0 && statements[^1] is Statement { Body: IExpression last })
                program = new Block(statements.Take(statements.Count - 1).Append(new Statement(new Return(last))));

            // A scope with a parent runs as a block, not as a program of its own.
            if (scope.Parent is null) scope = new Context(scope);
            // As in strict mode, an eval's var names are its own.
            scope.DeclareVars(program.VarNames);
            program.Run(scope);
            return scope.Return ?? UndefinedValue.Instance;
        }

        /// <summary>
        /// <c>Function("a", "b", "return a + b")</c>: a function with those parameters and body, as if it were written
        /// <c>function anonymous(a, b) { return a + b }</c>. Like JavaScript's, it only sees the global scope.
        /// </summary>
        public static IValue NewFunction(IReadOnlyList<IValue> args)
        {
            Check("Function()");
            string parameters = string.Join(", ", args.Take(Math.Max(0, args.Count - 1)).Select(arg => arg.AsString()));
            string body = args.Count == 0 ? "" : args[^1].AsString();
            Block parsed = Interpreter.Parse($"function anonymous({parameters}\n) {{\n{body}\n}}");
            FunctionDeclaration declaration = parsed.Children.OfType<FunctionDeclaration>().Single();
            return new FunctionValue(new Context(), declaration.Parameters, declaration.Body, FunctionKind.Normal, "anonymous");
        }

        private sealed class Scope : IDisposable
        {
            private Action? restore;
            public Scope(Action restore) => this.restore = restore;
            public void Dispose()
            {
                restore?.Invoke();
                restore = null;
            }
        }
    }

    /// <summary>
    /// <c>globalThis</c>: the built-in globals as an object, which a script can also add its own to
    /// (<c>globalThis.config = ...</c>), so they can be read by name anywhere in the program. Each program has its own
    /// (see <see cref="Realm"/>). Unlike JavaScript, a script's top-level variables aren't its properties.
    /// </summary>
    public sealed class GlobalObject : IValue
    {
        private readonly ObjectValue added;

        internal GlobalObject(Realm realm)
        {
            added = new ObjectValue(realm.ObjectPrototype);
        }

        /// <summary>A global by name: one the script added, or a built-in.</summary>
        internal IValue Get(string name)
        {
            IValue value = added.Get(new StringValue(name), added);
            return value is UndefinedValue && !added.HasOwn(new StringValue(name)) ? Globals.Get(name) : value;
        }

        /// <summary>Whether there's a global of this name, built in or added, so reading it by name isn't a ReferenceError.</summary>
        internal bool Has(string name) =>
            name is "globalThis" or "undefined" || Globals.Get(name) is not UndefinedValue || Operations.In(new StringValue(name), added);

        /// <summary>Whether a script has added a global of this name, which can then be assigned by name.</summary>
        internal bool HasAdded(string name) => added.HasOwn(new StringValue(name));

        internal void DefineHostBinding(string name, IValue value) =>
            added.DefineOwn(new StringValue(name), value, enumerable: false);

        public IValue this[IValue key]
        {
            get => key is StringValue name && name.Value == "globalThis" ? this
                : key is StringValue text && Globals.Get(text.Value) is not UndefinedValue && !added.HasOwn(key) ? Globals.Get(text.Value)
                : added[key];
            set => added[key] = value;
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "[object global]";
    }
}

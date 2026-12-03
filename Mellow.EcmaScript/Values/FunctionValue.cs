using System.Runtime.CompilerServices;
using Mellow.EcmaScript.Coroutines;

namespace Mellow.EcmaScript.Values
{
    /// <summary>What kind of script function a <see cref="FunctionValue"/> is, which decides how it treats <c>this</c> and <c>new</c>.</summary>
    public enum FunctionKind
    {
        /// <summary><c>function f() {}</c>: gets <c>this</c> from the call, and can be called with <c>new</c>.</summary>
        Normal,
        /// <summary><c>x => x * 2</c>: takes <c>this</c>, <c>args</c> and <c>super</c> from where it was written, and can't be called with <c>new</c>.</summary>
        Arrow,
        /// <summary>A method, getter or setter in a class or object literal: can use <c>super</c>, and can't be called with <c>new</c>.</summary>
        Method,
        /// <summary>A class (see <see cref="ClassValue"/>): can only be called with <c>new</c>.</summary>
        Class,
    }

    /// <summary>Whether a function runs straight through, or can pause.</summary>
    public enum FunctionMode
    {
        /// <summary>Runs its body when called, and returns its result.</summary>
        Normal,
        /// <summary><c>function* f() {}</c>: calling it gives a <see cref="GeneratorValue"/>, which runs the body a <c>yield</c> at a time.</summary>
        Generator,
        /// <summary><c>async function f() {}</c>: calling it runs the body up to its first <c>await</c>, and gives a <see cref="PromiseValue"/> for its result.</summary>
        Async,
        /// <summary><c>async function* f() {}</c>: calling it gives an <see cref="AsyncGeneratorValue"/>, which can both <c>await</c> and <c>yield</c>.</summary>
        AsyncGenerator,
    }

    /// <summary>A value that <c>new</c> can create objects with.</summary>
    public interface IConstructor : IFunction
    {
        /// <summary>
        /// Creates an object. <paramref name="newTarget"/> is the function <c>new</c> was applied to, whose <c>prototype</c>
        /// the new object gets: a subclass, when a class's constructor reaches its parent's through <c>super(...)</c>.
        /// </summary>
        IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget);
    }

    public class FunctionValue : IConstructor, IPropertyHolder
    {
        public FunctionValue(Context context, Parameters parameters, IBlock body)
            : this(context, parameters, body, FunctionKind.Normal, "") { }

        /// <summary>A function with plain named parameters, and optionally a rest parameter.</summary>
        public FunctionValue(Context context, IEnumerable<string> argumentNames, IBlock body, string? restName = null)
            : this(context, Parameters.FromNames(argumentNames, restName), body) { }

        public FunctionValue(Context context, Parameters parameters, IBlock body, FunctionKind kind, string name, IValue? homeObject = null, FunctionMode mode = FunctionMode.Normal)
        {
            Parameters = parameters;
            Context = context;
            Body = body;
            Kind = kind;
            Name = name;
            this.homeObject = homeObject;
            Mode = mode;
        }

        /// <summary>The parameters: names or patterns, with any defaults, and any rest parameter.</summary>
        public Parameters Parameters { get; }

        public Context Context { get; }
        public IBlock Body { get; }
        public FunctionKind Kind { get; }

        /// <summary>Whether it's a generator or async function.</summary>
        public FunctionMode Mode { get; }

        /// <summary>The function's name, as <c>f.name</c> gives it: <c>""</c> for an anonymous function.</summary>
        public string Name { get; }

        /// <summary>
        /// For a method, the object it was defined on (a class's prototype, the class itself for a static method, or an
        /// object literal), whose prototype <c>super.name</c> reads from.
        /// </summary>
        internal virtual IValue? HomeObject => homeObject;

        private readonly IValue? homeObject;

        /// <summary>For a class that extends another, the parent class, where static members not found on this one are looked up.</summary>
        internal virtual IValue? StaticParent => null;

        /// <summary>The function's own properties, created on first use. <c>name</c> and <c>prototype</c> are among them, hidden.</summary>
        private ObjectValue? properties;

        private ObjectValue Properties => properties ??= CreateProperties();

        private ObjectValue CreateProperties()
        {
            ObjectValue result = new ObjectValue(StaticParent ?? Realm.Current.FunctionPrototype);
            result.DefineOwn(new StringValue("name"), new StringValue(Name), enumerable: false);
            result.DefineOwn(new StringValue("length"), new IntegerValue(Length), enumerable: false);
            if (Kind is FunctionKind.Normal or FunctionKind.Class && Mode == FunctionMode.Normal)
            {
                ObjectValue prototype = CreatePrototype();
                prototype.DefineOwn(new StringValue("constructor"), this, enumerable: false);
                result.DefineOwn(new StringValue("prototype"), prototype, enumerable: false);
            }
            return result;
        }

        /// <summary>The object that becomes the prototype of objects this function creates with <c>new</c>.</summary>
        protected virtual ObjectValue CreatePrototype() => Realm.NewObject();

        /// <summary><c>f.length</c>: how many parameters come before the first with a default, or the rest parameter.</summary>
        public int Length
        {
            get
            {
                int count = 0;
                foreach (BindingElement element in Parameters.Elements)
                {
                    if (element.Default is not null) break;
                    count++;
                }
                return count;
            }
        }

        /// <summary>The <c>prototype</c> property, if it's an object.</summary>
        internal ObjectValue? PrototypeObject => Properties.Get(new StringValue("prototype"), this) as ObjectValue;

        public IValue this[IValue key]
        {
            get => Get(key, this);
            set => Properties.Set(key, value, this);
        }

        internal IValue Get(IValue key, IValue receiver) => Properties.Get(key, receiver);

        public void DefineOwn(IValue key, IValue value, bool enumerable = true) => Properties.DefineOwn(key, value, enumerable);

        public void DeleteOwn(IValue key) => Properties.DeleteOwn(key);

        /// <summary>The object holding the function's own properties, for <c>Object.freeze</c> and its kind.</summary>
        internal ObjectValue OwnPropertyStore => Properties;

        public void DefineAccessor(IValue key, IFunction? getter, IFunction? setter, bool enumerable = true) =>
            Properties.DefineAccessor(key, getter, setter, enumerable);

        /// <summary>Own enumerable properties, such as static fields, in order.</summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties =>
            properties?.OwnProperties ?? Enumerable.Empty<KeyValuePair<IValue, IValue>>();

        public virtual IValue Call(IValue ThisValue, IEnumerable<IValue> arguments)
        {
            StackGuard.Check();
            if (Mode != FunctionMode.Normal) return CallPausing(ThisValue, arguments);
            return Run(Bind(ThisValue, arguments, null)) ?? UndefinedValue.Instance;
        }

        /// <summary>
        /// Calls a generator or async function. It's separate from <see cref="Call"/>, and never inlined, so that its
        /// locals don't make every ordinary call's stack frame bigger, which would limit how deep scripts can recurse.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private IValue CallPausing(IValue ThisValue, IEnumerable<IValue> arguments)
        {
            switch (Mode)
            {
                case FunctionMode.Generator:
                    // The parameters are bound now, but the body doesn't start until the first next().
                    return new GeneratorValue(this, Bind(ThisValue, arguments, null));

                case FunctionMode.AsyncGenerator:
                    return new AsyncGeneratorValue(this, Bind(ThisValue, arguments, null));

                case FunctionMode.Async:
                    Context scope;
                    try
                    {
                        scope = Bind(ThisValue, arguments, null);
                    }
                    catch (Exception exception)
                    {
                        // As in JavaScript, an async function never throws: binding its parameters failing rejects its promise.
                        return PromiseValue.Rejected(ScriptException.ToValue(exception));
                    }
                    return AsyncFunction.Start(Body, scope);

                default:
                    throw new InvalidOperationException("Not a generator or async function");
            }
        }

        /// <summary>
        /// <c>new f(...)</c>: a new object whose prototype is <c>newTarget.prototype</c>, passed to the function as <c>this</c>.
        /// If the function returns an object, that's the result instead.
        /// </summary>
        public virtual IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            if (Kind != FunctionKind.Normal || Mode != FunctionMode.Normal)
                throw new ScriptException(new ErrorValue("TypeError", $"{Describe()} is not a constructor"));
            StackGuard.Check();
            ObjectValue instance = new ObjectValue(PrototypeFor(newTarget));
            IValue? result = Run(Bind(instance, arguments, newTarget));
            return PropertyAccess.IsObject(result) ? result! : instance;
        }

        /// <summary>The prototype for an object created by <c>new</c> on <paramref name="newTarget"/>.</summary>
        internal static IValue PrototypeFor(IFunction newTarget) =>
            (newTarget is FunctionValue function ? function.PrototypeObject : newTarget[new StringValue("prototype")] as ObjectValue)
            ?? (IValue)UndefinedValue.Instance;

        /// <summary>Runs the body in a scope made by <see cref="Bind"/>, giving the value it returned, or <c>null</c> if none.</summary>
        protected IValue? Run(Context innerContext)
        {
            Body.Run(innerContext);

            if (innerContext.Jump != Jump.None)
                throw new Exception(innerContext.UnhandledJumpMessage());

            return innerContext.Return;
        }

        /// <summary>
        /// A new scope with the parameters bound. It's a separate method, never inlined, so that its locals aren't on
        /// the stack while the body runs: that frame is repeated for every level of recursion, which sets how deep
        /// scripts can recurse before a RangeError.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        protected Context Bind(IValue thisValue, IEnumerable<IValue> arguments, IFunction? newTarget)
        {
            bool arrow = Kind == FunctionKind.Arrow;

            // An arrow function's scope has no this of its own, so the name is looked up in the scope it was written in.
            Context innerContext = new Context(Context, arrow ? null : thisValue);
            List<IValue> values = arguments as List<IValue> ?? arguments.ToList();

            if (!arrow)
            {
                innerContext.Function = this;
                innerContext.NewTarget = newTarget;

                // Every argument is also in args, unless a parameter has that name. It's bound first, so defaults can
                // use it. An arrow function sees the args of the function it's in.
                if (!Parameters.BindsArguments)
                    innerContext.Add("arguments", new ListValue(values));
            }

            // Parameters are bound in order, so a default can use the parameters before it: function(a, b = a * 2).
            IReadOnlyList<BindingElement> elements = Parameters.Elements;
            for (int i = 0; i < elements.Count; i++)
                elements[i].Receive(innerContext, i < values.Count ? values[i] : UndefinedValue.Instance);

            // The rest parameter is always a list, empty when there are no more arguments.
            Parameters.Rest?.Receive(innerContext, new ListValue(values.Skip(elements.Count)));

            // The body's var names exist, as undefined, from the start. One with a parameter's name keeps its value.
            if (Body is Block block) innerContext.DeclareVars(block.VarNames);

            return innerContext;
        }

        /// <summary>How the function is named in an error: <c>f</c>, or <c>anonymous function</c>.</summary>
        internal string Describe() => Name.Length > 0 ? Name : "anonymous function";

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => (Kind, Mode) switch
        {
            (FunctionKind.Arrow, FunctionMode.Async) => $"async ({Parameters}) => {{ ... }}",
            (FunctionKind.Arrow, _) => $"({Parameters}) => {{ ... }}",
            (_, FunctionMode.Generator) => $"function* {Name}({Parameters}) {{ ... }}",
            (_, FunctionMode.Async) => $"async function {Name}({Parameters}) {{ ... }}",
            (_, FunctionMode.AsyncGenerator) => $"async function* {Name}({Parameters}) {{ ... }}",
            _ => $"function {Name}({Parameters}) {{ ... }}",
        };
    }
}

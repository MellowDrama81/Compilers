namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A class, made by <c>class Name { ... }</c>. It's a function whose body is the class's constructor, which can only
    /// be called with <c>new</c>. Methods, getters and setters live on its <c>prototype</c> (static ones on the class
    /// itself), and instance fields are set on each new object before the constructor's body runs.
    /// </summary>
    /// <remarks>
    /// A class that extends another (<see cref="Parent"/>) doesn't create its objects: its constructor calls
    /// <c>super(...)</c>, which has the parent create the object (with this class's prototype), and only then is
    /// <c>this</c> available. A class with no constructor of its own passes its arguments straight to the parent's.
    /// </remarks>
    public class ClassValue : FunctionValue
    {
        private readonly List<FieldInitialiser> fields = new List<FieldInitialiser>();

        internal ClassValue(Context scope, string name, Parameters parameters, IBlock body, bool hasConstructor, IConstructor? parent, IValue parentPrototype)
            : base(scope, parameters, body, FunctionKind.Class, name, null)
        {
            HasConstructor = hasConstructor;
            Parent = parent;
            this.parentPrototype = parentPrototype;
        }

        private readonly IValue parentPrototype;

        /// <summary>Whether the class body has a <c>constructor</c>.</summary>
        public bool HasConstructor { get; }

        /// <summary>The class after <c>extends</c>, or <c>null</c>.</summary>
        public IConstructor? Parent { get; }

        internal override IValue? StaticParent => Parent;

        /// <summary>The constructor's <c>super.name</c> reads from the parent's prototype, as the methods' does.</summary>
        internal override IValue? HomeObject => PrototypeObject;

        protected override ObjectValue CreatePrototype() => new ObjectValue(parentPrototype);

        /// <summary>
        /// The scope a class's methods see: the one it was defined in, plus its own name. Instance and static fields
        /// are evaluated in it too.
        /// </summary>
        internal Context Scope => Context;

        /// <summary>Adds an instance field, set on each new object in the order the fields were declared.</summary>
        internal void AddField(IValue key, IResolvable? initialiser) => fields.Add(new FieldInitialiser(key, initialiser));

        /// <summary>The private methods, getters and setters each new object gets, before its fields are set.</summary>
        private List<(PrivateName Name, PrivateElements.Slot Slot)>? privateMethods;

        internal void AddPrivateMethods(List<(PrivateName Name, PrivateElements.Slot Slot)> methods) => privateMethods = methods;

        public override IValue Call(IValue ThisValue, IEnumerable<IValue> arguments) =>
            throw new ScriptException(new ErrorValue("TypeError", $"Class constructor {Describe()} cannot be invoked without 'new'"));

        public override IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            StackGuard.Check();

            if (Parent is null)
            {
                ObjectValue instance = new ObjectValue(PrototypeFor(newTarget));
                InitialiseFields(instance);
                if (!HasConstructor) return instance;
                IValue? result = Run(Bind(instance, arguments, newTarget));
                return PropertyAccess.IsObject(result) ? result! : instance;
            }

            if (!HasConstructor) return ConstructParent(arguments, newTarget);

            // this isn't available until super(...) has run: see SuperCall.
            Context scope = Bind(UninitialisedThis.Instance, arguments, newTarget);
            IValue? returned = Run(scope);
            if (PropertyAccess.IsObject(returned)) return returned!;
            if (scope.ThisValue is UninitialisedThis)
                throw new ScriptException(new ErrorValue("ReferenceError", "Must call super constructor in derived class before accessing 'this' or returning from derived constructor"));
            return scope.ThisValue;
        }

        /// <summary><c>super(...)</c>: has the parent class create the object, then sets this class's fields on it.</summary>
        internal IValue ConstructParent(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            IValue instance = Parent!.Construct(arguments, newTarget);
            InitialiseFields(instance);
            return instance;
        }

        private void InitialiseFields(IValue instance)
        {
            if (privateMethods is not null)
                foreach ((PrivateName name, PrivateElements.Slot slot) in privateMethods) PrivateElements.Add(instance, name, slot);

            foreach (FieldInitialiser field in fields)
            {
                // Each initialiser runs with this as the new object, so arrow functions in it keep that this.
                IValue value = field.Initialiser?.Resolve(new Context(Scope, instance)) ?? UndefinedValue.Instance;
                if (field.Key is PrivateName name) PrivateElements.Add(instance, name, PrivateElements.Slot.Field(value));
                else if (instance is IPropertyHolder holder) holder.DefineOwn(field.Key, value);
                else instance[field.Key] = value;
            }
        }

        public override string ToString() => $"class {Name} {{ ... }}";

        private sealed record FieldInitialiser(IValue Key, IResolvable? Initialiser);
    }

    /// <summary>
    /// <c>this</c> in a derived class's constructor before <c>super(...)</c> has run. Reading it is a <c>ReferenceError</c>.
    /// </summary>
    internal sealed class UninitialisedThis : IValue
    {
        public static UninitialisedThis Instance { get; } = new UninitialisedThis();

        private UninitialisedThis() { }

        public IValue this[IValue key] { get => throw Error(); set => throw Error(); }

        public static ScriptException Error() =>
            new ScriptException(new ErrorValue("ReferenceError", "Must call super constructor in derived class before accessing 'this'"));

        public bool Equals(IValue? other) => ReferenceEquals(this, other);
    }
}

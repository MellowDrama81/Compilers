using System.Runtime.CompilerServices;
using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// A private name, <c>#x</c>, as one class declares it. Each time a class is defined, each private name in its body
    /// gets a new one, so two classes (or two evaluations of one class expression) never share private members, even
    /// with the same spelling. The class's scope holds it under its spelling (<c>"#x"</c>), which no variable can have,
    /// so code inside the class finds it as it finds a variable.
    /// </summary>
    internal sealed class PrivateName : IValue
    {
        public PrivateName(string description)
        {
            Description = description;
        }

        /// <summary>The name as written, with its <c>#</c>.</summary>
        public string Description { get; }

        public IValue this[IValue key] { get => UndefinedValue.Instance; set { } }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => Description;

        /// <summary>
        /// The private name <paramref name="spelling"/> as the class around <paramref name="context"/> declared it. Using
        /// one no enclosing class declares is a SyntaxError, as in JavaScript.
        /// </summary>
        public static PrivateName Find(Context context, string spelling)
        {
            try
            {
                if (context[spelling] is PrivateName name) return name;
            }
            catch (UndeclaredException)
            {
            }
            throw new ScriptException(new ErrorValue("SyntaxError", $"Private field '{spelling}' must be declared in an enclosing class"));
        }
    }

    /// <summary>
    /// The private members of every object that has some, kept apart from its properties, so nothing that lists or
    /// copies properties (<c>Object.keys</c>, <c>JSON.stringify</c>, spread, <c>Reflect.ownKeys</c>, a Proxy) sees them.
    /// An object's entry goes when the object does.
    /// </summary>
    internal static class PrivateElements
    {
        private static readonly ConditionalWeakTable<object, Dictionary<PrivateName, Slot>> table = new ConditionalWeakTable<object, Dictionary<PrivateName, Slot>>();

        /// <summary>
        /// One private member: a field, whose value can change; a method, which can't be assigned; or a getter and/or
        /// setter. A method's or accessor's slot is shared by every instance, since it never changes.
        /// </summary>
        internal sealed class Slot
        {
            public IValue Value = UndefinedValue.Instance;
            public bool IsMethod;
            public bool IsAccessor;
            public IFunction? Getter;
            public IFunction? Setter;

            public static Slot Field(IValue value) => new Slot { Value = value };
        }

        /// <summary>Whether <paramref name="target"/> has the private member: what <c>#x in obj</c> asks.</summary>
        public static bool Has(IValue target, PrivateName name) =>
            table.TryGetValue(target, out Dictionary<PrivateName, Slot>? slots) && slots.ContainsKey(name);

        /// <summary>Gives <paramref name="target"/> a private member, as a class does when it creates or defines it.</summary>
        public static void Add(IValue target, PrivateName name, Slot slot)
        {
            if (!PropertyAccess.IsObject(target))
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot define private member {name} on {ValueFormatter.FormatNested(target)}"));
            if (!table.GetOrCreateValue(target).TryAdd(name, slot))
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot initialize {name} twice on the same object"));
        }

        /// <summary><c>obj.#x</c>: a field's value, a method, or what a getter gives.</summary>
        public static IValue Get(IValue target, PrivateName name)
        {
            Slot slot = Find(target, name, "read", "from");
            if (!slot.IsAccessor) return slot.Value;
            if (slot.Getter is null) throw new ScriptException(new ErrorValue("TypeError", $"'{name}' was defined without a getter"));
            return slot.Getter.Call(target, Array.Empty<IValue>());
        }

        /// <summary><c>obj.#x = value</c>: sets a field, or calls a setter. A method can't be assigned.</summary>
        public static void Set(IValue target, PrivateName name, IValue value)
        {
            Slot slot = Find(target, name, "write", "to");
            if (slot.IsMethod) throw new ScriptException(new ErrorValue("TypeError", $"Private method {name} is not writable"));
            if (!slot.IsAccessor)
            {
                slot.Value = value;
                return;
            }
            if (slot.Setter is null) throw new ScriptException(new ErrorValue("TypeError", $"'{name}' was defined without a setter"));
            slot.Setter.Call(target, new[] { value });
        }

        private static Slot Find(IValue target, PrivateName name, string verb, string preposition)
        {
            if (table.TryGetValue(target, out Dictionary<PrivateName, Slot>? slots) && slots.TryGetValue(name, out Slot? slot)) return slot;
            throw new ScriptException(new ErrorValue("TypeError", $"Cannot {verb} private member {name} {preposition} an object whose class did not declare it"));
        }

        /// <summary>
        /// The private methods, getters and setters defined on <paramref name="collector"/>, an object a class defines
        /// them on as if they were properties (see <see cref="ClassDefinition"/>), as slots to give each object.
        /// </summary>
        public static List<(PrivateName Name, Slot Slot)> Collect(ObjectValue collector)
        {
            List<(PrivateName, Slot)> result = new List<(PrivateName, Slot)>();
            foreach ((IValue key, IValue value) in collector.RawOwnProperties)
            {
                if (key is not PrivateName name) continue;
                result.Add((name, value is Accessor accessor
                    ? new Slot { IsAccessor = true, Getter = accessor.Getter, Setter = accessor.Setter }
                    : new Slot { Value = value, IsMethod = true }));
            }
            return result;
        }
    }

    /// <summary><c>obj.#x</c>: a private member, which only code inside the class that declares <c>#x</c> can use.</summary>
    public class PrivateMemberAccess : IPostfix, IAssignableResolvable, IReference, IAssignmentTarget
    {
        [Nonterminal]
        public PrivateMemberAccess(IPostfix target, [Literal(".")] Token dot, Token<Patterns.PrivateIdentifier> name)
        {
            Target = target;
            Name = name.Value;
        }

        public IPostfix Target { get; }

        /// <summary>The name as written, with its <c>#</c>.</summary>
        public string Name { get; }

        public IValue Resolve(Context context) => Chain.End(((IReference)this).ResolveReference(context, out _));

        IValue? IChainLink.ResolveLink(Context context) => ((IReference)this).ResolveReference(context, out _);

        IValue? IReference.ResolveReference(Context context, out IValue target)
        {
            IValue? value = Chain.Resolve(Target, context);
            target = value ?? UndefinedValue.Instance;
            return value is null ? null : PrivateElements.Get(value, PrivateName.Find(context, Name));
        }

        public void Assign(Context context, IValue value) => PrivateElements.Set(Target.Resolve(context), PrivateName.Find(context, Name), value);

        public IValue Update(Context context, Func<IValue, IValue?> compute)
        {
            IValue target = Target.Resolve(context);
            PrivateName name = PrivateName.Find(context, Name);
            IValue current = PrivateElements.Get(target, name);
            IValue? updated = compute(current);
            if (updated is null) return current;
            PrivateElements.Set(target, name, updated);
            return updated;
        }

        public override string ToString() => $"{Target}.{Name}";
    }

    /// <summary><c>obj?.#x</c>: like <c>obj.#x</c>, but <c>undefined</c> when <c>obj</c> is <c>null</c> or <c>undefined</c>.</summary>
    public class OptionalPrivateMemberAccess : IPostfix, IReference
    {
        [Nonterminal]
        public OptionalPrivateMemberAccess(IPostfix target, [Literal("?.")] Token op, Token<Patterns.PrivateIdentifier> name)
        {
            Target = target;
            Name = name.Value;
        }

        public IPostfix Target { get; }
        public string Name { get; }

        public IValue Resolve(Context context) => Chain.End(((IReference)this).ResolveReference(context, out _));

        IValue? IChainLink.ResolveLink(Context context) => ((IReference)this).ResolveReference(context, out _);

        IValue? IReference.ResolveReference(Context context, out IValue target)
        {
            IValue? value = Chain.Resolve(Target, context);
            target = value ?? UndefinedValue.Instance;
            if (value is null or NullValue or UndefinedValue) return null;
            return PrivateElements.Get(value, PrivateName.Find(context, Name));
        }

        public override string ToString() => $"{Target}?.{Name}";
    }

    /// <summary>
    /// <c>#x in obj</c>: whether <c>obj</c> has the private member <c>#x</c>, which is how to check that an object was
    /// made by the class, without the error reading <c>obj.#x</c> would give.
    /// </summary>
    public class PrivateIn : IRelational
    {
        [Nonterminal]
        public PrivateIn(Token<Patterns.PrivateIdentifier> name, [Keyword("in")] Token op, IShift right)
        {
            Name = name.Value;
            Right = right;
        }

        public string Name { get; }
        public IShift Right { get; }

        public IValue Resolve(Context context)
        {
            IValue target = Right.Resolve(context);
            if (!PropertyAccess.IsObject(target))
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot use 'in' operator to search for '{Name}' in {ValueFormatter.FormatNested(target)}"));
            return BooleanValue.From(PrivateElements.Has(target, PrivateName.Find(context, Name)));
        }

        public override string ToString() => $"{Name} in {Right}";
    }

    /// <summary>
    /// <c>new.target</c>: in a function or class constructor called with <c>new</c>, the function <c>new</c> was applied
    /// to (for a class that extends another, the derived class); otherwise <c>undefined</c>. An arrow function sees its
    /// enclosing function's.
    /// </summary>
    public class NewTarget : IFactor
    {
        [Nonterminal]
        public NewTarget([Keyword("new")] Token keyword, [Literal(".")] Token dot, [Keyword("target")] Token target) { }

        public IValue Resolve(Context context) => (IValue?)context.FunctionScope?.NewTarget ?? UndefinedValue.Instance;

        public override string ToString() => "new.target";
    }

    /// <summary>
    /// <c>static { ... }</c> in a class body: code that runs once, when the class is defined, in order with the static
    /// fields, with <c>this</c> as the class. Its <c>var</c>s are its own, and it can use the class's private members.
    /// </summary>
    public class StaticBlock : IClassMember
    {
        [Nonterminal]
        public StaticBlock([Keyword("static")] Token keyword, Block body)
        {
            Body = body;
        }

        public Block Body { get; }

        internal void Run(Context scope, ClassValue owner)
        {
            Context blockScope = new Context(scope, owner);
            blockScope.DeclareVars(Body.VarNames);
            Body.Run(blockScope);
            if (blockScope.Return is not null)
                throw new ScriptException(new ErrorValue("SyntaxError", "Illegal return statement in a class static block"));
            if (blockScope.Jump != Jump.None) throw new Exception(blockScope.UnhandledJumpMessage());
        }

        public override string ToString() => "static { ... }";
    }
}

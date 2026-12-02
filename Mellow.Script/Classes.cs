using Mellow.Compilers;
using Mellow.Script.Initialisers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// An expression that makes an anonymous function or class, which takes the name of what it's assigned to:
    /// <c>const f = () => 1</c> and <c>{f: function() {}}</c> give functions named <c>f</c>, as in JavaScript.
    /// </summary>
    public interface INamedDefinition : IResolvable
    {
        IValue Resolve(Context context, string name);
    }

    /// <summary>
    /// <c>class Name { ... }</c> or <c>class Name extends Parent { ... }</c>: declares <c>Name</c> in the current scope.
    /// Like <c>let</c>, the name can't be used before the declaration has run (see <see cref="ClassValue"/>).
    /// </summary>
    public class ClassDeclaration : IClosedBlock
    {
        [Nonterminal]
        public ClassDeclaration([Keyword("class")] Token keyword, Token<Patterns.Identifier> name, ClassBody body)
            : this(name, null, body) { }

        [Nonterminal]
        public ClassDeclaration([Keyword("class")] Token keyword, Token<Patterns.Identifier> name, ClassHeritage heritage, ClassBody body)
            : this(name, heritage, body) { }

        private ClassDeclaration(Token<Patterns.Identifier> name, ClassHeritage? heritage, ClassBody body)
        {
            Name = name.Value;
            Definition = new ClassDefinition(heritage, body);
        }

        public string Name { get; }
        internal ClassDefinition Definition { get; }

        public void Run(Context context) => context.Add(Name, Definition.Create(context, Name));

        public override string ToString() => $"class {Name} {Definition}";
    }

    /// <summary>
    /// <c>class { ... }</c> or <c>class extends Parent { ... }</c> as an expression. It has no name of its own (so that
    /// <c>class A {}</c> as a statement is always a declaration), but takes the name it's declared with:
    /// <c>const Point = class { ... }</c>.
    /// </summary>
    public class ClassExpression : IFactor, INamedDefinition
    {
        /// <summary>
        /// <c>class Name { ... }</c> as a value. At the start of a statement the same text is a declaration, which costs
        /// less and so wins. The name is in scope inside the class only.
        /// </summary>
        [Nonterminal(Cost = 1)]
        public ClassExpression([Keyword("class")] Token keyword, Token<Patterns.Identifier> name, ClassBody body)
        {
            Definition = new ClassDefinition(null, body);
            OwnName = name.Value;
        }

        [Nonterminal(Cost = 1)]
        public ClassExpression([Keyword("class")] Token keyword, Token<Patterns.Identifier> name, ClassHeritage heritage, ClassBody body)
        {
            Definition = new ClassDefinition(heritage, body);
            OwnName = name.Value;
        }

        /// <summary>The name written after <c>class</c>, or null for an anonymous class.</summary>
        public string? OwnName { get; }

        [Nonterminal]
        public ClassExpression([Keyword("class")] Token keyword, ClassBody body)
        {
            Definition = new ClassDefinition(null, body);
        }

        [Nonterminal]
        public ClassExpression([Keyword("class")] Token keyword, ClassHeritage heritage, ClassBody body)
        {
            Definition = new ClassDefinition(heritage, body);
        }

        internal ClassDefinition Definition { get; }

        public IValue Resolve(Context context) => Definition.Create(context, OwnName ?? "");

        public IValue Resolve(Context context, string name) => Definition.Create(context, OwnName ?? name);

        public override string ToString() => $"class {Definition}";
    }

    /// <summary><c>extends Parent</c>: any expression up to a call or member access, such as <c>extends Base</c> or <c>extends mixin(Base)</c>.</summary>
    public class ClassHeritage : ISourceNode
    {
        [Nonterminal]
        public ClassHeritage([Keyword("extends")] Token keyword, IPostfix parent)
        {
            Parent = parent;
        }

        public IPostfix Parent { get; }

        public override string ToString() => $"extends {Parent}";
    }

    /// <summary>The members of a class, in braces.</summary>
    public class ClassBody : ISourceNode
    {
        [Nonterminal]
        public ClassBody([Literal("{")] Token leftBrace, IEnumerable<IClassMember> members, [Literal("}")] Token rightBrace)
        {
            Members = members.ToArray();
        }

        [Nonterminal]
        public ClassBody([Literal("{")] Token leftBrace, [Literal("}")] Token rightBrace)
        {
            Members = Array.Empty<IClassMember>();
        }

        public IReadOnlyList<IClassMember> Members { get; }
    }

    /// <summary>Anything in a class body: an element, a <c>static</c> one, or a stray <c>;</c>.</summary>
    public interface IClassMember : ISourceNode
    {
    }

    /// <summary>
    /// A method (<see cref="MethodDefinition"/>), getter, setter or field (<see cref="FieldDefinition"/>) in a class
    /// body. The method called <c>constructor</c> is the class's constructor.
    /// </summary>
    public interface IClassElement : IClassMember
    {
    }

    /// <summary><c>static</c> before a method, getter, setter or field: it belongs to the class itself rather than its instances.</summary>
    public class StaticMember : IClassMember
    {
        [Nonterminal]
        public StaticMember([Keyword("static")] Token keyword, IClassElement element)
        {
            Element = element;
        }

        public IClassElement Element { get; }

        public override string ToString() => $"static {Element}";
    }

    /// <summary>
    /// A field: <c>name = value;</c>, or <c>name;</c>. An instance field is set on each new object, before the constructor's
    /// body runs (or, in a class that extends another, when <c>super(...)</c> returns), with <c>this</c> as the new object.
    /// A static field is set on the class once it's defined. As for statements, the <c>;</c> is required.
    /// </summary>
    public class FieldDefinition : IClassElement
    {
        [Nonterminal]
        public FieldDefinition(PropertyName name, [Literal("=")] Token equals, IResolvable value, StatementEnd end)
        {
            Name = name;
            Value = value;
        }

        [Nonterminal]
        public FieldDefinition(PropertyName name, StatementEnd end)
        {
            Name = name;
        }

        public PropertyName Name { get; }
        public IResolvable? Value { get; }

        public override string ToString() => Value is null ? $"{Name};" : $"{Name} = {Value};";
    }

    /// <summary>A lone <c>;</c> in a class body, which does nothing.</summary>
    public class EmptyClassMember : IClassMember
    {
        [Nonterminal]
        public EmptyClassMember([Literal(";")] Token end) { }

        public override string ToString() => ";";
    }

    /// <summary>What a class declaration or expression describes, and how a class is made from it.</summary>
    internal sealed class ClassDefinition
    {
        private static readonly IBlock emptyBody = new EmptyBody();

        public ClassDefinition(ClassHeritage? heritage, ClassBody body)
        {
            Heritage = heritage;
            Members = body.Members;
            MethodDefinition[] constructors = Members.OfType<MethodDefinition>().Where(method => method.Name.Is("constructor")).ToArray();
            Constructor = constructors.FirstOrDefault();
            hasDuplicateConstructor = constructors.Length > 1;
            hasPausingConstructor = Members.OfType<PausingMethodDefinition>().Any(method => method.Name.Is("constructor"));
        }

        public ClassHeritage? Heritage { get; }
        public IReadOnlyList<IClassMember> Members { get; }
        public MethodDefinition? Constructor { get; }

        private readonly bool hasDuplicateConstructor;
        private readonly bool hasPausingConstructor;

        /// <summary>
        /// Makes the class: evaluates the parent, defines the methods, getters and setters (and works out computed keys)
        /// in order, then sets the static fields in order. The methods see a scope with the class's own name in it,
        /// read-only, so they can refer to the class even if the variable it was assigned to changes.
        /// </summary>
        public ClassValue Create(Context context, string name)
        {
            if (hasDuplicateConstructor)
                throw new ScriptException(new ErrorValue("SyntaxError", "A class may only have one constructor"));
            if (hasPausingConstructor)
                throw new ScriptException(new ErrorValue("SyntaxError", "A class constructor can't be a generator or async method"));

            IConstructor? parent = null;
            IValue parentPrototype = Realm.Current.ObjectPrototype;
            if (Heritage is not null)
            {
                IValue parentValue = Heritage.Parent.Resolve(context);
                if (parentValue is not IConstructor constructor || parentValue is FunctionValue { Kind: FunctionKind.Arrow or FunctionKind.Method })
                    throw new ScriptException(new ErrorValue("TypeError", $"Class extends value {ValueFormatter.FormatNested(parentValue)} is not a constructor"));
                parent = constructor;
                parentPrototype = constructor is FunctionValue function
                    ? function.PrototypeObject ?? (IValue)UndefinedValue.Instance
                    : constructor[new StringValue("prototype")];
                if (parentPrototype is not ObjectValue)
                    throw new ScriptException(new ErrorValue("TypeError", $"Class extends value {ValueFormatter.FormatNested(parentValue)} does not have a valid prototype"));
            }

            Context scope = new Context(context);
            ClassValue result = new ClassValue(scope, name, Constructor?.Parameters ?? Parameters.None, (IBlock?)Constructor?.Body ?? emptyBody,
                Constructor is not null, parent, parentPrototype);
            if (name.Length > 0)
            {
                scope.Add(name, result);
                scope.MakeConstant(name);
            }

            ObjectValue prototype = result.PrototypeObject!;
            List<(IValue Key, IResolvable? Value)> staticFields = new List<(IValue, IResolvable?)>();
            foreach (IClassMember member in Members)
            {
                bool isStatic = member is StaticMember;
                IClassElement? element = member is StaticMember staticMember ? staticMember.Element : member as IClassElement;
                switch (element)
                {
                    case MethodDefinition method when !isStatic && ReferenceEquals(method, Constructor):
                        break;
                    case MethodLikeDefinition method:
                        // Class methods aren't enumerable, so for…in and Object.keys on an instance don't list them.
                        method.Define(scope, isStatic ? result : prototype, enumerable: false);
                        break;
                    case FieldDefinition field when isStatic:
                        staticFields.Add((field.Name.Resolve(scope), field.Value));
                        break;
                    case FieldDefinition field:
                        result.AddField(field.Name.Resolve(scope), field.Value);
                        break;
                }
            }

            // Static fields are set once the class exists, with this as the class.
            foreach ((IValue key, IResolvable? value) in staticFields)
                result.DefineOwn(key, value?.Resolve(new Context(scope, result)) ?? UndefinedValue.Instance);

            return result;
        }

        public override string ToString() => Heritage is null ? "{ ... }" : $"{Heritage} {{ ... }}";

        /// <summary>The body of a class without a constructor.</summary>
        private sealed class EmptyBody : IBlock
        {
            public void Run(Context context) { }
        }
    }
}

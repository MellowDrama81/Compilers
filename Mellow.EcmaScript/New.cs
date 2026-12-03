using Mellow.Compilers;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// What <c>new</c> can be applied to: a name, a property of one (<c>new shapes.Circle(1)</c>, <c>new lib["Map"]()</c>)
    /// or an expression in brackets. Calls aren't included, so in <c>new Foo()</c> the brackets are <c>new</c>'s
    /// arguments, as in JavaScript; <c>new (factory())()</c> needs the brackets.
    /// </summary>
    public interface INewCallee : ISourceNode
    {
        IValue Resolve(Context context);
    }

    /// <summary><c>callee.name</c> after <c>new</c>.</summary>
    public class NewCalleeMember : INewCallee
    {
        [Nonterminal]
        public NewCalleeMember(INewCallee target, [Literal(".")] Token dot, Token<Patterns.IdentifierName> name)
        {
            Target = target;
            Key = new StringValue(name.Value);
        }

        public INewCallee Target { get; }
        public StringValue Key { get; }

        public IValue Resolve(Context context) => Target.Resolve(context)[Key];

        public override string ToString() => $"{Target}.{Key.Value}";
    }

    /// <summary><c>callee[key]</c> after <c>new</c>.</summary>
    public class NewCalleeIndex : INewCallee
    {
        [Nonterminal]
        public NewCalleeIndex(INewCallee target, [Literal("[")] Token leftBracket, IExpression key, [Literal("]")] Token rightBracket)
        {
            Target = target;
            Key = key;
        }

        public INewCallee Target { get; }
        public IExpression Key { get; }

        public IValue Resolve(Context context) => Target.Resolve(context)[Key.Resolve(context)];

        public override string ToString() => $"{Target}[{Key}]";
    }

    /// <summary>
    /// <c>new Foo(a, b)</c>: creates an object with a class or function (see <see cref="IConstructor"/>). Built-ins
    /// like <c>Map</c> and <c>Date</c> work with or without <c>new</c>. Applying it to anything else is a <c>TypeError</c>,
    /// as is applying it to an arrow function or a method.
    /// </summary>
    public class New : IPostfix
    {
        [Nonterminal]
        public New([Keyword("new")] Token keyword, INewCallee callee, [Literal("(")] Token leftBracket, [Separator(",")] IEnumerable<Element> arguments, [Literal(")")] Token rightBracket)
        {
            Keyword = keyword;
            Callee = callee;
            Arguments = arguments.ToArray();
        }

        [Nonterminal]
        public New([Keyword("new")] Token keyword, INewCallee callee, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket)
        {
            Keyword = keyword;
            Callee = callee;
            Arguments = Array.Empty<Element>();
        }

        /// <summary>The <c>new</c>, whose position a stack trace shows for the call.</summary>
        public Token Keyword { get; }

        public INewCallee Callee { get; }
        public IReadOnlyList<Element> Arguments { get; }

        public IValue Resolve(Context context)
        {
            IValue target = Callee.Resolve(context);
            return Construct(target, Element.ResolveAll(Arguments, context), Callee, Keyword);
        }

        internal static IValue Construct(IValue target, IReadOnlyList<IValue> arguments, object source, Token site)
        {
            CallStack.Enter(target, site);
            return CallStack.Exit(Construct(target, arguments, source));
        }

        private static IValue Construct(IValue target, IReadOnlyList<IValue> arguments, object source) => target switch
        {
            IConstructor constructor => constructor.Construct(arguments, constructor),
            NativeFunction native => native.Call(UndefinedValue.Instance, arguments),
            _ => throw new ScriptException(new ErrorValue("TypeError", $"{source} is not a constructor")),
        };

        public override string ToString() => $"new {Callee}({string.Join(", ", Arguments)})";
    }

    /// <summary>
    /// <c>new Foo</c>, with no argument list: the same as <c>new Foo()</c>. It can't be followed by a call or member
    /// access, which would belong to the callee instead (<c>new a.B</c> is <c>new (a.B)</c>), so <c>(new Foo).x</c>
    /// needs the brackets, as in JavaScript.
    /// </summary>
    public class NewWithoutArguments : IUpdate
    {
        [Nonterminal]
        public NewWithoutArguments([Keyword("new")] Token keyword, INewCallee callee)
        {
            Keyword = keyword;
            Callee = callee;
        }

        public Token Keyword { get; }
        public INewCallee Callee { get; }

        public IValue Resolve(Context context) => New.Construct(Callee.Resolve(context), Array.Empty<IValue>(), Callee, Keyword);

        public override string ToString() => $"new {Callee}";
    }

    /// <summary>
    /// <c>super(a, b)</c> in a derived class's constructor: has the parent class create the object, which then becomes
    /// <c>this</c>. Until then, <c>this</c> can't be used, and it can only be called once.
    /// </summary>
    public class SuperCall : IPostfix
    {
        [Nonterminal]
        public SuperCall([Keyword("super")] Token keyword, [Literal("(")] Token leftBracket, [Separator(",")] IEnumerable<Element> arguments, [Literal(")")] Token rightBracket)
        {
            Arguments = arguments.ToArray();
        }

        [Nonterminal]
        public SuperCall([Keyword("super")] Token keyword, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket)
        {
            Arguments = Array.Empty<Element>();
        }

        public IReadOnlyList<Element> Arguments { get; }

        public IValue Resolve(Context context)
        {
            // Arrow functions have no scope of their own for this, so one in a constructor can call super(...) too.
            Context? scope = context.FunctionScope;
            if (scope?.Function is not ClassValue { Parent: not null } constructor || scope.NewTarget is null)
                throw new ScriptException(new ErrorValue("SyntaxError", "'super' keyword unexpected here"));

            IValue[] arguments = Element.ResolveAll(Arguments, context);
            if (scope.ThisValue is not UninitialisedThis)
                throw new ScriptException(new ErrorValue("ReferenceError", "Super constructor may only be called once"));

            scope.ThisValue = constructor.ConstructParent(arguments, scope.NewTarget);
            return UndefinedValue.Instance;
        }

        public override string ToString() => $"super({string.Join(", ", Arguments)})";
    }

    /// <summary>
    /// <c>super.name</c> or <c>super[key]</c> in a method: the property from the prototype of the object the method was
    /// defined on, so <c>super.greet()</c> calls the parent class's <c>greet</c>, with the same <c>this</c>.
    /// </summary>
    public class SuperMember : IPostfix, IReference
    {
        [Nonterminal]
        public SuperMember([Keyword("super")] Token keyword, [Literal(".")] Token dot, Token<Patterns.IdentifierName> name)
        {
            Key = new StringValue(name.Value);
        }

        [Nonterminal]
        public SuperMember([Keyword("super")] Token keyword, [Literal("[")] Token leftBracket, IExpression key, [Literal("]")] Token rightBracket)
        {
            Computed = key;
        }

        /// <summary>The name after <c>super.</c>, or <c>null</c> for <c>super[key]</c>.</summary>
        public StringValue? Key { get; }

        /// <summary>The key in <c>super[key]</c>, or <c>null</c>.</summary>
        public IExpression? Computed { get; }

        public IValue Resolve(Context context) => Chain.End(((IReference)this).ResolveReference(context, out _));

        IValue? IChainLink.ResolveLink(Context context) => ((IReference)this).ResolveReference(context, out _);

        IValue? IReference.ResolveReference(Context context, out IValue target)
        {
            IValue home = context.FunctionScope?.Function?.HomeObject
                ?? throw new ScriptException(new ErrorValue("SyntaxError", "'super' keyword unexpected here"));
            target = context["this"];
            IValue key = Key ?? Computed!.Resolve(context);
            IValue parent = home switch
            {
                ObjectValue obj => obj.Prototype,
                FunctionValue function => function.StaticParent ?? UndefinedValue.Instance,
                _ => UndefinedValue.Instance,
            };
            return Operations.IsNullish(parent) ? UndefinedValue.Instance : PropertyAccess.Get(parent, key, target);
        }

        public override string ToString() => Computed is null ? $"super.{Key!.Value}" : $"super[{Computed}]";
    }
}

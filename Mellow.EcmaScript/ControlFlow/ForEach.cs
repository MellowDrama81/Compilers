using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.ControlFlow
{
    /// <summary>
    /// What a <c>for…of</c> or <c>for…in</c> loop gives each item to: a declaration (<c>let x</c>, <c>const [k, v]</c>,
    /// <c>var x</c>), or an existing variable, property, element or assignment pattern (<c>x</c>, <c>obj.p</c>, <c>[a, b]</c>).
    /// </summary>
    public abstract class ForBinding : ISourceNode
    {
        /// <summary>Gives <paramref name="item"/> to the binding, and returns the scope the loop's body runs in.</summary>
        public abstract Context Bind(Context outer, IValue item);
    }

    /// <summary>
    /// A declaration on the left of <c>for…of</c> or <c>for…in</c>. There's no initialiser: each iteration declares the
    /// names afresh, in a scope of its own, so closures made in different iterations don't share them.
    /// </summary>
    public abstract class ForDeclaration : ForBinding
    {
        protected ForDeclaration(DeclarationKind kind, IBindingTarget target)
        {
            Kind = kind;
            Target = target;
        }

        public DeclarationKind Kind { get; }
        public IBindingTarget Target { get; }

        public override Context Bind(Context outer, IValue item)
        {
            // A var is the function's, so it keeps the last item after the loop; let and const are the iteration's own.
            Context scope = new Context(outer);
            VariableDeclarator.BindTarget(Target, scope, Kind, item);
            return scope;
        }

        public override string ToString() => $"{Kind.ToString().ToLowerInvariant()} {Target}";
    }

    /// <summary><c>var x</c> in <c>for (var x of items)</c>.</summary>
    public class ForVar : ForDeclaration
    {
        [Nonterminal]
        public ForVar([Keyword("var")] Token keyword, IBindingTarget target) : base(DeclarationKind.Var, target) { }
    }

    /// <summary><c>let x</c> in <c>for (let x of items)</c>.</summary>
    public class ForLet : ForDeclaration
    {
        [Nonterminal]
        public ForLet([Keyword("let")] Token keyword, IBindingTarget target) : base(DeclarationKind.Let, target) { }
    }

    /// <summary><c>const x</c> in <c>for (const x of items)</c>: a new constant each iteration.</summary>
    public class ForConst : ForDeclaration
    {
        [Nonterminal]
        public ForConst([Keyword("const")] Token keyword, IBindingTarget target) : base(DeclarationKind.Const, target) { }
    }

    /// <summary><c>x</c>, <c>obj.p</c> or <c>[a, b]</c> in <c>for (x of items)</c>: assigned each item, like <c>x = item</c>.</summary>
    public class ForAssignment : ForBinding
    {
        [Nonterminal]
        public ForAssignment(IAssignmentTarget target)
        {
            Target = target;
        }

        public IAssignmentTarget Target { get; }

        public override Context Bind(Context outer, IValue item)
        {
            Target.Assign(outer, item);
            return outer;
        }

        public override string ToString() => Target.ToString() ?? "";
    }

    /// <summary>A loop that runs its body once for each item of a sequence: <c>for…of</c> or <c>for…in</c>.</summary>
    public abstract class ForEachLoop : ILabelledLoop
    {
        protected ForEachLoop(ForBinding binding, IBlock body)
        {
            Binding = binding;
            Body = body;
        }

        public ForBinding Binding { get; }
        public IBlock Body { get; }

        /// <summary>The items to loop over, evaluated once, before the first iteration.</summary>
        protected abstract IEnumerable<IValue> Items(Context context);

        public void Run(Context context) => Run(context, Array.Empty<string>());

        public void Run(Context context, IReadOnlyCollection<string> labels)
        {
            foreach (IValue item in Items(context))
            {
                Context scope = Binding.Bind(context, item);
                Body.Run(scope);
                if (LoopControl.ShouldExit(scope, labels))
                {
                    if (scope != context) context.TakeInterruption(scope);
                    return;
                }
            }
        }
    }

    /// <summary>
    /// <c>for (binding of iterable) statement</c>: runs the body for each item of a list, string (each character), Set
    /// (each value) or Map (each <c>[key, value]</c> pair), through the iterator protocol (<see cref="IIterable"/>).
    /// A list is read live, as in JavaScript, so items pushed by the body are visited too.
    /// </summary>
    public abstract class ForOfLoop : ForEachLoop
    {
        protected ForOfLoop(ForBinding binding, IResolvable iterable, IBlock body) : base(binding, body)
        {
            Iterable = iterable;
        }

        public IResolvable Iterable { get; }

        protected override IEnumerable<IValue> Items(Context context) =>
            Iteration.Values(Iterable.Resolve(context), Iterable, "looped over with for…of");

        public override string ToString() => $"for ({Binding} of {Iterable}) {Body}";
    }

    public class ForOf : ForOfLoop, IClosedBlock
    {
        [Nonterminal]
        public ForOf([Keyword("for")] Token keyword, [Literal("(")] Token leftBracket, ForBinding binding, [Keyword("of")] Token of, IResolvable iterable, [Literal(")")] Token rightBracket, IClosedBlock body)
            : base(binding, iterable, body) { }
    }

    /// <summary>A <c>for…of</c> whose body ends in an <c>if</c> with no <c>else</c>.</summary>
    public class OpenForOf : ForOfLoop, IOpenBlock
    {
        [Nonterminal]
        public OpenForOf([Keyword("for")] Token keyword, [Literal("(")] Token leftBracket, ForBinding binding, [Keyword("of")] Token of, IResolvable iterable, [Literal(")")] Token rightBracket, IOpenBlock body)
            : base(binding, iterable, body) { }
    }

    /// <summary>
    /// <c>for (binding in obj) statement</c>: runs the body for each key of an object (its own properties, then its
    /// prototype's), or each index of a list or string, as a string. See <see cref="Iteration.Keys"/>.
    /// </summary>
    public abstract class ForInLoop : ForEachLoop
    {
        protected ForInLoop(ForBinding binding, IExpression obj, IBlock body) : base(binding, body)
        {
            Object = obj;
        }

        public IExpression Object { get; }

        protected override IEnumerable<IValue> Items(Context context) => Iteration.Keys(Object.Resolve(context));

        public override string ToString() => $"for ({Binding} in {Object}) {Body}";
    }

    public class ForIn : ForInLoop, IClosedBlock
    {
        [Nonterminal]
        public ForIn([Keyword("for")] Token keyword, [Literal("(")] Token leftBracket, ForBinding binding, [Keyword("in")] Token @in, IExpression obj, [Literal(")")] Token rightBracket, IClosedBlock body)
            : base(binding, obj, body) { }
    }

    /// <summary>A <c>for…in</c> whose body ends in an <c>if</c> with no <c>else</c>.</summary>
    public class OpenForIn : ForInLoop, IOpenBlock
    {
        [Nonterminal]
        public OpenForIn([Keyword("for")] Token keyword, [Literal("(")] Token leftBracket, ForBinding binding, [Keyword("in")] Token @in, IExpression obj, [Literal(")")] Token rightBracket, IOpenBlock body)
            : base(binding, obj, body) { }
    }
}

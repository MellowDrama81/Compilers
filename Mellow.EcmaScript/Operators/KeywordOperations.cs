using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Values;
namespace Mellow.EcmaScript.Operators
{
    /// <summary>
    /// <c>typeof x</c>: <c>"number"</c>, <c>"string"</c> (characters too), <c>"boolean"</c>, <c>"undefined"</c>,
    /// <c>"function"</c> or <c>"object"</c> (which includes <c>null</c>, as in JavaScript). A name that doesn't exist
    /// gives <c>"undefined"</c> rather than a <c>ReferenceError</c>.
    /// </summary>
    public class TypeOf : UnaryOperation, IUnary
    {
        [Nonterminal]
        public TypeOf([Keyword("typeof")] Token op, IUnary child) : base(op, child) { }

        public override IValue Resolve(Context context)
        {
            if (Child is not Variable) return base.Resolve(context);
            try
            {
                return base.Resolve(context);
            }
            catch (UndeclaredException)
            {
                return new StringValue("undefined");
            }
        }

        public override IValue Apply(IValue child) => new StringValue(Operations.TypeOf(child));
    }

    /// <summary><c>void x</c>: evaluates <c>x</c> and gives <c>undefined</c>.</summary>
    public class Void : UnaryOperation, IUnary
    {
        [Nonterminal]
        public Void([Keyword("void")] Token op, IUnary child) : base(op, child) { }

        public override IValue Apply(IValue child) => UndefinedValue.Instance;
    }

    /// <summary>
    /// <c>delete obj.name</c> or <c>delete obj[key]</c>: removes a property. Gives <c>true</c> unless the property is
    /// still there afterwards (see <see cref="Operations.Delete"/>). <c>delete name</c> leaves a variable alone and
    /// gives <c>false</c>. Anything else is evaluated and gives <c>true</c>.
    /// </summary>
    public class Delete : IUnary
    {
        [Nonterminal]
        public Delete([Keyword("delete")] Token op, IUnary target)
        {
            Op = op;
            Target = target;
        }

        public Token Op { get; }
        public IUnary Target { get; }

        public IValue Resolve(Context context)
        {
            // Brackets don't matter: delete (obj.name) works too.
            ISourceNode target = Target;
            while (target is Brackets brackets) target = brackets.Child;

            // In an optional chain, a skipped chain (null from Chain.Resolve) or a null owner after ?. deletes nothing
            // and gives true, as in JavaScript: delete a?.b is true when a is null.
            switch (target)
            {
                case MemberAccess member:
                    return DeleteFrom(Chain.Resolve(member.Target, context), member.Key);
                case Index index:
                    IValue? owner = Chain.Resolve(index.Target, context);
                    return owner is null ? BooleanValue.True : DeleteFrom(owner, index.Key.Resolve(context));
                case OptionalMemberAccess member:
                    return DeleteFromOptional(Chain.Resolve(member.Target, context), _ => member.Key);
                case OptionalIndex index:
                    return DeleteFromOptional(Chain.Resolve(index.Target, context), _ => index.Key.Resolve(context));
                case Variable:
                    return BooleanValue.False;
                default:
                    ((IExpression)target).Resolve(context);
                    return BooleanValue.True;
            }
        }

        private static IValue DeleteFrom(IValue? owner, IValue key) =>
            owner is null ? BooleanValue.True : BooleanValue.From(Operations.Delete(owner, key));

        private static IValue DeleteFromOptional(IValue? owner, Func<IValue, IValue> key) =>
            owner is null || Operations.IsNullish(owner) ? BooleanValue.True : BooleanValue.From(Operations.Delete(owner, key(owner)));

        public override string ToString() => $"delete {Target}";
    }

    /// <summary>
    /// <c>key in obj</c>: whether <c>obj</c> has the property <c>key</c>, its own or its prototype's. For a list, whether
    /// the index is in range. Throws a TypeError if <c>obj</c> isn't an object (a list, Map, Set and so on count).
    /// </summary>
    public class In : BinaryOperation, IRelational
    {
        [Nonterminal]
        public In(IRelational left, [Keyword("in")] Token op, IShift right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => BooleanValue.From(Operations.In(left, right));
    }

    /// <summary>
    /// <c>value instanceof Type</c>: whether <c>Type.prototype</c> is on <c>value</c>'s prototype chain, for a class or
    /// constructor function. For a built-in constructor (<c>Map</c>, <c>Date</c>, <c>Error</c> and so on), whether the
    /// value is one of its kind. Throws a TypeError if <c>Type</c> isn't a function.
    /// </summary>
    public class InstanceOf : BinaryOperation, IRelational
    {
        [Nonterminal]
        public InstanceOf(IRelational left, [Keyword("instanceof")] Token op, IShift right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => BooleanValue.From(Operations.InstanceOf(left, right));
    }
}
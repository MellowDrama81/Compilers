using Mellow.Compilers;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// A link in a chain of member accesses, indexes and calls (<c>a.b[0].c()</c>). An optional link
    /// (<c>a?.b</c>) that meets <c>null</c> or <c>undefined</c> skips the rest of the chain, which then gives
    /// <c>undefined</c>: in <c>a?.b.c()</c>, neither <c>.c</c> nor the call is evaluated when <c>a</c> is null. Brackets
    /// end a chain, so <c>(a?.b).c</c> still reads <c>.c</c> of <c>undefined</c>.
    /// </summary>
    internal interface IChainLink
    {
        /// <summary>The link's value, or <c>null</c> when an optional link in the chain skipped the rest.</summary>
        IValue? ResolveLink(Context context);
    }

    /// <summary>A link that reads a property of an object, which becomes <c>this</c> when the property is called.</summary>
    internal interface IReference : IChainLink
    {
        /// <summary>The property's value, or <c>null</c> when the chain was skipped; <paramref name="target"/> is the object.</summary>
        IValue? ResolveReference(Context context, out IValue target);
    }

    internal static class Chain
    {
        /// <summary>Evaluates a link's target: <c>null</c> when an optional link in the chain skipped the rest.</summary>
        public static IValue? Resolve(IPostfix node, Context context) =>
            node is IChainLink link ? link.ResolveLink(context) : node.Resolve(context);

        /// <summary>The value of a whole chain: <c>undefined</c> when it was skipped.</summary>
        public static IValue End(IValue? value) => value ?? UndefinedValue.Instance;
    }

    /// <summary><c>obj?.name</c>: <c>undefined</c> (skipping the rest of the chain) when <c>obj</c> is null or undefined.</summary>
    public class OptionalMemberAccess : IPostfix, IReference
    {
        [Nonterminal]
        public OptionalMemberAccess(IPostfix target, [Literal("?.")] Token op, Token<Patterns.IdentifierName> name)
        {
            Target = target;
            Op = op;
            Name = name;
            Key = new StringValue(name.Value);
        }

        public IPostfix Target { get; }
        public Token Op { get; }
        public Token<Patterns.IdentifierName> Name { get; }
        public StringValue Key { get; }

        public IValue Resolve(Context context) => Chain.End(((IReference)this).ResolveReference(context, out _));

        IValue? IChainLink.ResolveLink(Context context) => ((IReference)this).ResolveReference(context, out _);

        IValue? IReference.ResolveReference(Context context, out IValue target)
        {
            IValue? value = Chain.Resolve(Target, context);
            target = value ?? UndefinedValue.Instance;
            return value is null || Operations.IsNullish(value) ? null : value[Key];
        }

        public override string ToString() => $"{Target}?.{Name.Value}";
    }

    /// <summary><c>list?.[i]</c>: <c>undefined</c> (skipping the rest of the chain) when <c>list</c> is null or undefined.</summary>
    public class OptionalIndex : IPostfix, IReference
    {
        [Nonterminal]
        public OptionalIndex(IPostfix target, [Literal("?.")] Token op, [Literal("[")] Token leftBracket, IExpression key, [Literal("]")] Token rightBracket)
        {
            Target = target;
            Op = op;
            LeftBracket = leftBracket;
            Key = key;
            RightBracket = rightBracket;
        }

        public IPostfix Target { get; }
        public Token Op { get; }
        public Token LeftBracket { get; }
        public IExpression Key { get; }
        public Token RightBracket { get; }

        public IValue Resolve(Context context) => Chain.End(((IReference)this).ResolveReference(context, out _));

        IValue? IChainLink.ResolveLink(Context context) => ((IReference)this).ResolveReference(context, out _);

        // The key is only evaluated when the target isn't null or undefined.
        IValue? IReference.ResolveReference(Context context, out IValue target)
        {
            IValue? value = Chain.Resolve(Target, context);
            target = value ?? UndefinedValue.Instance;
            return value is null || Operations.IsNullish(value) ? null : value[Key.Resolve(context)];
        }

        public override string ToString() => $"{Target}?.[{Key}]";
    }
}

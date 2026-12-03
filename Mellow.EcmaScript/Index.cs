using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>Indexing: <c>list[0]</c>, <c>obj["key"]</c>. Can be assigned to.</summary>
    public class Index : IPostfix, IAssignableResolvable, IReference, IAssignmentTarget
    {
        [Nonterminal]
        public Index(IPostfix target, [Literal("[")] Token leftBracket, IExpression key, [Literal("]")] Token rightBracket)
        {
            Target = target;
            LeftBracket = leftBracket;
            Key = key;
            RightBracket = rightBracket;
        }

        public IPostfix Target { get; }
        public Token LeftBracket { get; }
        public IExpression Key { get; }
        public Token RightBracket { get; }

        public IValue Resolve(Context context) => Chain.End(((IReference)this).ResolveReference(context, out _));

        IValue? IChainLink.ResolveLink(Context context) => ((IReference)this).ResolveReference(context, out _);

        IValue? IReference.ResolveReference(Context context, out IValue target)
        {
            IValue? value = Chain.Resolve(Target, context);
            target = value ?? UndefinedValue.Instance;
            return value?[Key.Resolve(context)];
        }

        public void Assign(Context context, IValue value)
        {
            IValue target = Target.Resolve(context);
            target[Key.Resolve(context)] = value;
        }

        public IValue Update(Context context, Func<IValue, IValue?> compute)
        {
            IValue target = Target.Resolve(context);
            IValue key = Key.Resolve(context);
            IValue current = target[key];
            IValue? updated = compute(current);
            if (updated is null) return current;
            target[key] = updated;
            return updated;
        }

        public override string ToString() => $"{Target}[{Key}]";
    }
}

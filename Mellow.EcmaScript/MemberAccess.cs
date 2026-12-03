using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>Property access: <c>obj.name</c>. Can be assigned to.</summary>
    public class MemberAccess : IPostfix, IAssignableResolvable, IReference, IAssignmentTarget
    {
        [Nonterminal]
        public MemberAccess(IPostfix target, [Literal(".")] Token dot, Token<Patterns.IdentifierName> name)
        {
            Target = target;
            Dot = dot;
            Name = name;
            Key = new StringValue(name.Value);
        }

        public IPostfix Target { get; }
        public Token Dot { get; }
        public Token<Patterns.IdentifierName> Name { get; }
        public StringValue Key { get; }

        public IValue Resolve(Context context) => Chain.End(((IReference)this).ResolveReference(context, out _));

        IValue? IChainLink.ResolveLink(Context context) => ((IReference)this).ResolveReference(context, out _);

        IValue? IReference.ResolveReference(Context context, out IValue target)
        {
            IValue? value = Chain.Resolve(Target, context);
            target = value ?? UndefinedValue.Instance;
            return value?[Key];
        }

        public void Assign(Context context, IValue value) => Target.Resolve(context)[Key] = value;

        public IValue Update(Context context, Func<IValue, IValue?> compute)
        {
            IValue target = Target.Resolve(context);
            IValue current = target[Key];
            IValue? updated = compute(current);
            if (updated is null) return current;
            target[Key] = updated;
            return updated;
        }

        public override string ToString() => $"{Target}.{Name.Value}";
    }
}

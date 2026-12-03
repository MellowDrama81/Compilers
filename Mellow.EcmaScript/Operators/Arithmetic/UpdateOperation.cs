using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Operators.Comparison;
using Mellow.EcmaScript.Operators.Logical;
using Mellow.EcmaScript.Values;
namespace Mellow.EcmaScript.Operators.Arithmetic
{
    /// <summary>
    /// <c>++x</c>, <c>--x</c>, <c>x++</c> or <c>x--</c>. The target is converted to a number as for <c>+x</c>, then
    /// changed by one. The prefix forms give the new value, the postfix forms the old one (as a number). The target's
    /// object and key are evaluated once, so <c>list[i++]++</c> moves <c>i</c> on by one.
    /// </summary>
    public abstract class UpdateOperation : IUpdate
    {
        protected UpdateOperation(IAssignableResolvable target, Token op, int change, bool prefix)
        {
            Target = target;
            Op = op;
            Change = new IntegerValue(change);
            Prefix = prefix;
        }

        public IAssignableResolvable Target { get; }
        public Token Op { get; }
        public IntegerValue Change { get; }
        public bool Prefix { get; }

        public IValue Resolve(Context context)
        {
            IValue old = UndefinedValue.Instance;
            IValue updated = Target.Update(context, value =>
            {
                // A BigInt stays a BigInt: x++ adds 1n.
                old = value is BigIntValue ? value : Operations.Positive(value);
                return Operations.Add(old, old is BigIntValue ? new BigIntValue(Change.Value) : Change);
            });
            return Prefix ? updated : old;
        }

        public override string ToString() => Prefix ? $"{Op.Value}{Target}" : $"{Target}{Op.Value}";
    }

    public class PrefixIncrement : UpdateOperation
    {
        [Nonterminal]
        public PrefixIncrement([Literal("++")] Token op, IAssignableResolvable target) : base(target, op, 1, true) { }
    }

    public class PrefixDecrement : UpdateOperation
    {
        [Nonterminal]
        public PrefixDecrement([Literal("--")] Token op, IAssignableResolvable target) : base(target, op, -1, true) { }
    }

    public class PostfixIncrement : UpdateOperation
    {
        [Nonterminal]
        public PostfixIncrement(IAssignableResolvable target, [SameLine, Literal("++")] Token op) : base(target, op, 1, false) { }
    }

    public class PostfixDecrement : UpdateOperation
    {
        [Nonterminal]
        public PostfixDecrement(IAssignableResolvable target, [SameLine, Literal("--")] Token op) : base(target, op, -1, false) { }
    }
}
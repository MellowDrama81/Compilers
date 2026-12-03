using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Bitwise;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Logical
{
    /// <summary>
    /// <c>a ?? b</c>: <c>a</c>, unless it's <c>null</c> or <c>undefined</c>, in which case <c>b</c>. Unlike <c>||</c>,
    /// other falsy values (<c>0</c>, <c>""</c>, <c>false</c>, <c>NaN</c>) are kept. The right side is only evaluated
    /// when it's needed. Chains group to the left; the operands are at the level of <c>|</c>, so <c>&amp;&amp;</c> and
    /// <c>||</c> need brackets (see <see cref="IShortCircuit"/>).
    /// </summary>
    public class NullishCoalescing : BinaryOperation, IShortCircuit
    {
        [Nonterminal]
        public NullishCoalescing(NullishCoalescing left, [Literal("??")] Token op, IBitwiseUnion right) : base(left, op, right) { }

        [Nonterminal]
        public NullishCoalescing(IBitwiseUnion left, [Literal("??")] Token op, IBitwiseUnion right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.IsNullish(left) ? right : left;

        public override IValue Resolve(Context context)
        {
            StackGuard.Check();
            IValue left = Left.Resolve(context);
            return Operations.IsNullish(left) ? Right.Resolve(context) : left;
        }
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators.Assignment
{
    public class NullishAssign : OperationAssign
    {
        [Nonterminal]
        public NullishAssign(IAssignableResolvable left, [Literal("??=")] Token op, IResolvable right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => Operations.IsNullish(left) ? right : left;

        /// <summary>
        /// As in JavaScript, <c>a ??= b</c> evaluates and assigns <c>b</c> only when the target is <c>null</c> or
        /// <c>undefined</c>. Otherwise the target is left alone. The result is the target's new value.
        /// </summary>
        public override IValue Resolve(Context context) => Left.Update(context, left => Operations.IsNullish(left) ? Right.Resolve(context) : null);
    }
}

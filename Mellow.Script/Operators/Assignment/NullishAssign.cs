using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script.Operators.Assignment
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
        public override IValue Resolve(Context context)
        {
            IValue left = Left.Resolve(context);
            if (!Operations.IsNullish(left)) return left;

            IValue value = Right.Resolve(context);
            Left.Assign(context, value);
            return value;
        }
    }
}

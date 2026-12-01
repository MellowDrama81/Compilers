using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Assignment
{
    public class LogicalAndAssign : OperationAssign
    {
        [Nonterminal]
        public LogicalAndAssign(IAssignableResolvable left, [Literal("&&=")] Token op, IResolvable right) : base(left, op, right) { }

        public override IValue Apply(IValue left, IValue right) => !left.AsBool() ? left : right;

        /// <summary>
        /// As in JavaScript, <c>a &&= b</c> evaluates and assigns <c>b</c> only when the target is truthy, and assigns it as it is
        /// rather than as a boolean. Otherwise the target is left alone. The result is the target's new value.
        /// </summary>
        public override IValue Resolve(Context context)
        {
            IValue left = Left.Resolve(context);
            if (!left.AsBool()) return left;

            IValue value = Right.Resolve(context);
            Left.Assign(context, value);
            return value;
        }
    }
}

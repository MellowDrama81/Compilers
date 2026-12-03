using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Operators.Assignment
{
    public abstract class OperationAssign : IResolvable
    {
        public OperationAssign(IAssignableResolvable left, Token op, IResolvable right)
        {
            Left = left;
            Op = op;
            Right = right;
        }

        public IAssignableResolvable Left { get; }
        public Token Op { get; }
        public IResolvable Right { get; }

        public abstract IValue Apply(IValue left, IValue right);

        /// <summary>The target's object and key are evaluated once, then the right side (see <see cref="IAssignableResolvable.Update"/>).</summary>
        public virtual IValue Resolve(Context context) => Left.Update(context, left => Apply(left, Right.Resolve(context)));
    }
}

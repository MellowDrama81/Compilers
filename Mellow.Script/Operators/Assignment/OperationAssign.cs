using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Assignment
{
    public abstract class OperationAssign : ExecutableResolvable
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

        public override IValue Resolve(Context context)
        {
            IValue left = Left.Resolve(context);
            IValue right = Right.Resolve(context);
            IValue value = Apply(left, right);
            Left.Assign(context, value);
            return value;
        }
    }
}

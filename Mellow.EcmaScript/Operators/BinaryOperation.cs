using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Operators
{
    public abstract class BinaryOperation : IResolvable
    {
        public BinaryOperation(IResolvable left, Token op, IResolvable right)
        {
            Left = left;
            Op = op;
            Right = right;
        }

        public IResolvable Left { get; }
        public Token Op { get; }
        public IResolvable Right { get; }

        public abstract IValue Apply(IValue left, IValue right);

        public virtual IValue Resolve(Context context)
        {
            StackGuard.Check();
            IValue left = Left.Resolve(context);
            IValue right = Right.Resolve(context);
            return Apply(left, right);
        }


        public override string ToString() => $"{Left} {Op.Value} {Right}";
    }
}

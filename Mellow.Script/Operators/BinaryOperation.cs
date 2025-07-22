using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators
{
    public abstract class BinaryOperation : IResolvable
    {
        public BinaryOperation(IResolvable left, string op, IResolvable right)
        {
            Left = left;
            Op = op;
            Right = right;
        }

        public IResolvable Left { get; }
        public string Op { get; }
        public IResolvable Right { get; }

        public abstract IValue Apply(IValue left, IValue right);

        public IValue Resolve(IValue context)
        {
            IValue left = Left.Resolve(context);
            IValue right = Right.Resolve(context);
            return Apply(left, right);
        }


        public override string ToString() => $"{Left} {Op.Value} {Right}";
    }
}

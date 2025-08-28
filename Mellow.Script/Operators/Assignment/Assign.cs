using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators.Assignment
{
    public class Assign : ExecutableResolvable
    {
        [Nonterminal]
        public Assign(IAssignable left, [Literal("=")]Token op, IResolvable right)
        {
            Left = left;
            Op = op;
            Right = right;
        }

        public IAssignable Left { get; }
        public Token Op { get; }
        public IResolvable Right { get; }

        public override IValue Resolve(Context context)
        {
            IValue value = Right.Resolve(context);

            Left.Assign(context, value);

            return value;
        }
    }
}

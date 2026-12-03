using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Operators.Assignment
{
    public class Assign : IResolvable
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

        public IValue Resolve(Context context)
        {
            IValue value = Right.Resolve(context);

            Left.Assign(context, value);

            return value;
        }
    }
}

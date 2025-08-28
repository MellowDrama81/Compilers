using Mellow.Compilers;
using Mellow.Script.Operators.Logical;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators
{
    public class TernaryOperation : IResolvable
    {
        [Nonterminal]
        public TernaryOperation(ILogicalIntersection condition, [Literal("?")]Token op1, IResolvable ifTrue, [Literal(":")] Token op2, IResolvable ifFalse)
        {
            Condition = condition;
            Op1 = op1;
            IfTrue = ifTrue;
            Op2 = op2;
            IfFalse = ifFalse;
        }

        public ILogicalIntersection Condition { get; }
        public Token Op1 { get; }
        public IResolvable IfTrue { get; }
        public Token Op2 { get; }
        public IResolvable IfFalse { get; }

        public IValue Resolve(Context context)
        {
            IValue condition = Condition.Resolve(context);
            if (condition.AsBool())
                return IfTrue.Resolve(context);
            else
                return IfFalse.Resolve(context);
        }
    }
}

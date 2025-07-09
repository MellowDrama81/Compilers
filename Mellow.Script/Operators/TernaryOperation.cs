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
        public TernaryOperation(LogicalIntersection condition, Token op1, Expression ifTrue, Token op2, Expression ifFalse)
        {
            Condition = condition;
            Op1 = op1;
            IfTrue = ifTrue;
            Op2 = op2;
            IfFalse = ifFalse;
        }

        public LogicalIntersection Condition { get; }
        public Token Op1 { get; }
        public Expression IfTrue { get; }
        public Token Op2 { get; }
        public Expression IfFalse { get; }

        public IValue Resolve(IValue context)
        {
            IValue condition = Condition.Resolve(context);
            if (condition.AsBool())
                return IfTrue.Resolve(context);
            else
                return IfFalse.Resolve(context);
        }
    }
}

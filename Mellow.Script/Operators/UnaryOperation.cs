using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Operators
{
    public abstract class UnaryOperation : IResolvable
    {
        public UnaryOperation(Token op, IResolvable child)
        {
            Op = op;
            Child = child;
        }

        public Token Op { get; }
        public IResolvable Child { get; }

        public abstract IValue Apply(IValue child);

        public virtual IValue Resolve(Context context)
        {
            IValue child = Child.Resolve(context);
            return Apply(child);
        }
    }
}

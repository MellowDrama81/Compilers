using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public abstract class ExecutableResolvable : StandardNode, IExecutableResolvable
    {
        public void Execute(IValue context)
        {
            Resolve(context);
        }

        public abstract IValue Resolve(IValue context);
    }
}

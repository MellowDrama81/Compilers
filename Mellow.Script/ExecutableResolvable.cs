using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public abstract class ExecutableResolvable : IExecutable, IResolvable
    {
        public void Execute(Context context)
        {
            Resolve(context);
        }

        public abstract IValue Resolve(Context context);
    }
}

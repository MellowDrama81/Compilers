using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript
{
    public interface IExecutable : ISourceNode
    {
        void Execute(Context context);
    }
}

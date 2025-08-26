using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class TransparentResolvable : SourceNode, IResolvable
    {
        public TransparentResolvable(IResolvable child)
        {
            Child = child;
        }

        public IResolvable Child { get; }

        public IValue Resolve(IValue context) => Child.Resolve(context);

        public override string? ToString() => Child.ToString();
    }
}

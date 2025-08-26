using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class TrueConstant : SourceNode, IResolvable
    {
        [Nonterminal]
        public TrueConstant([Literal("true")] Token source)
        {
            Source = source;
        }

        public Token Source { get; }

        public IValue Resolve(IValue context) => BooleanValue.True;
    }
}

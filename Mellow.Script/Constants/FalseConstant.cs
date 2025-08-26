using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class FalseConstant : SourceNode, IResolvable
    {
        [Nonterminal]
        public FalseConstant([Literal("false")] Token source)
        {
            Source = source;
        }

        public Token Source { get; }

        public IValue Resolve(IValue context) => BooleanValue.False;
    }
}

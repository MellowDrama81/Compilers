using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class UndefinedConstant : SourceNode, IResolvable
    {
        [Nonterminal]
        public UndefinedConstant([Literal("undefined")] Token source)
        {
            Source = source;
        }

        public Token Source { get; }

        public IValue Resolve(IValue context) => UndefinedValue.Instance;
    }
}

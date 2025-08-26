using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class StringConstant : SourceNode, IResolvable
    {
        [Nonterminal]
        public StringConstant([Pattern(typeof(Patterns.String))] Token source)
        {
            Source = source;
            Value = new StringValue(source.Value.Substring(1, source.Value.Length - 2).Unescape());
        }

        public Token Source { get; }

        public StringValue Value { get; }

        public IValue Resolve(IValue context) => Value;
    }
}

using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class IntegerConstant : IResolvable
    {
        [Nonterminal]
        public IntegerConstant([Pattern(typeof(Patterns.Integer))] Token source)
        {
            Source = source;
            Value = new IntegerValue(long.Parse(source.Value));
        }

        public Token Source { get; }

        public IntegerValue Value { get; }

        public IValue Resolve(IValue context) => Value;
    }
}

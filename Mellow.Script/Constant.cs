using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Constant : IResolvable
    {
        [Nonterminal]
        public Constant([Terminal("NUMBER")]Token source)
        {
            Source = source;
            Value = new NumberValue(Double.Parse(source.Value));
        }

        public Token Source { get; }

        public IValue Value { get; }

        public IValue Resolve(IValue context) => Value;

        public override string ToString() => Value.ToString() ?? Source.Value;
    }
}

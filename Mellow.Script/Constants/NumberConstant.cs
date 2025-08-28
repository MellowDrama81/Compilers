using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class NumberConstant : IConstant
    {
        [Nonterminal]
        public NumberConstant([Pattern(typeof(Patterns.Number))] Token source)
        {
            Source = source;
            Value = new NumberValue(double.Parse(source.Value));
        }

        public Token Source { get; }

        public NumberValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class IntegerConstant : IConstant
    {
        [Nonterminal]
        public IntegerConstant(Token<IntegerPattern> source)
        {
            Source = source;
            Value = new IntegerValue(long.Parse(source.Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        public Token Source { get; }

        public IntegerValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

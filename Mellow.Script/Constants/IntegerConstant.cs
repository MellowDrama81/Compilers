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
            // A literal too big for 64 bits is a number, as JavaScript would read it, rather than a parse failure.
            Value = long.TryParse(source.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long integer)
                ? new IntegerValue(integer)
                : new NumberValue(double.Parse(source.Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        public Token Source { get; }

        /// <summary>The literal as written, as error messages show it.</summary>
        public override string ToString() => Source.Value;

        /// <summary>An integer, or a number if the literal doesn't fit in 64 bits.</summary>
        public IValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

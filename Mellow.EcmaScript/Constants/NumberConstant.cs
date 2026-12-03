using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Constants
{
    public class NumberConstant : IConstant
    {
        [Nonterminal]
        public NumberConstant(Token<Patterns.Number> source)
        {
            Source = source;
            // Invariant culture: with the host's, "2.5" would be 25 in cultures that use "." to group thousands.
            Value = new NumberValue(double.Parse(source.Value.Replace("_", ""), System.Globalization.CultureInfo.InvariantCulture));
        }

        public Token Source { get; }

        /// <summary>The literal as written, as error messages show it.</summary>
        public override string ToString() => Source.Value;

        public NumberValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

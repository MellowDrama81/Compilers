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
        public IntegerConstant(Token<Patterns.Integer> source)
        {
            Source = source;
            string digits = source.Value.Replace("_", "");
            // A literal too big for 64 bits is a number, as JavaScript would read it, rather than a parse failure.
            Value = long.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long integer)
                ? new IntegerValue(integer)
                : new NumberValue(double.Parse(digits, System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary><c>0xFF</c>, <c>0b1010</c> or <c>0o17</c>: an integer, or a number if it doesn't fit in 64 bits.</summary>
        [Nonterminal]
        public IntegerConstant(Token<Patterns.RadixInteger> source)
        {
            Source = source;
            string digits = source.Value[2..].Replace("_", "");
            int radix = char.ToLowerInvariant(source.Value[1]) switch { 'x' => 16, 'b' => 2, _ => 8 };
            System.Numerics.BigInteger value = 0;
            foreach (char digit in digits) value = value * radix + Convert.ToInt32(digit.ToString(), 16);
            // Parsing the digits rounds to the nearest double, which converting the BigInteger directly doesn't always do.
            Value = value <= long.MaxValue
                ? new IntegerValue((long)value)
                : new NumberValue(double.Parse(value.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture));
        }

        public Token Source { get; }

        /// <summary>The literal as written, as error messages show it.</summary>
        public override string ToString() => Source.Value;

        /// <summary>An integer, or a number if the literal doesn't fit in 64 bits.</summary>
        public IValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

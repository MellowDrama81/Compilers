using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Constants
{
    public class IntegerConstant : IConstant
    {
        [Nonterminal]
        public IntegerConstant(Token<Patterns.Integer> source)
        {
            Source = source;
            string digits = source.Value.Replace("_", "");
            // A literal beyond 2⁵³ is a number, rounded as JavaScript would read it.
            Value = long.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long integer)
                    && integer <= Operators.Operations.MaxExactInteger
                ? new IntegerValue(integer)
                : new NumberValue(double.Parse(digits, System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary><c>0xFF</c>, <c>0b1010</c> or <c>0o17</c>: an integer, or a number beyond 2⁵³.</summary>
        [Nonterminal]
        public IntegerConstant(Token<Patterns.RadixInteger> source)
        {
            Source = source;
            string digits = source.Value[2..].Replace("_", "");
            int radix = char.ToLowerInvariant(source.Value[1]) switch { 'x' => 16, 'b' => 2, _ => 8 };
            System.Numerics.BigInteger value = 0;
            foreach (char digit in digits) value = value * radix + Convert.ToInt32(digit.ToString(), 16);
            // Parsing the digits rounds to the nearest double, which converting the BigInteger directly doesn't always do.
            Value = value <= Operators.Operations.MaxExactInteger
                ? new IntegerValue((long)value)
                : new NumberValue(double.Parse(value.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture));
        }

        public Token Source { get; }

        /// <summary>The literal as written, as error messages show it.</summary>
        public override string ToString() => Source.Value;

        /// <summary>An integer, or a number if the literal is beyond 2⁵³.</summary>
        public IValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

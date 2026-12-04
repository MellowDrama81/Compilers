using System.Globalization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public class NumberValue : IValue, IEquatable<NumberValue>
    {
        public NumberValue(double value)
        {
            Value = value;
        }

        public double Value { get; }

        internal const int SubnormalExponent = 1074;

        internal static BigInteger ExactBinaryUnits(double number)
        {
            // Every finite double is an integer multiple of the least positive subnormal, 2^-1074.
            ulong bits = BitConverter.DoubleToUInt64Bits(number);
            int exponent = (int)((bits >> 52) & 0x7ff);
            ulong mantissa = bits & 0x000f_ffff_ffff_ffffUL;
            if (exponent != 0) mantissa |= 1UL << 52;
            BigInteger magnitude = (BigInteger)mantissa << Math.Max(exponent - 1, 0);
            return double.IsNegative(number) ? -magnitude : magnitude;
        }

        internal static double FromBinaryUnits(BigInteger units) => RoundBinaryInteger(units, -SubnormalExponent);

        internal static double RoundBinaryInteger(BigInteger integer, int exponent = 0)
        {
            BigInteger magnitude = BigInteger.Abs(integer);
            int discarded = (int)Math.Max(0, magnitude.GetBitLength() - 53);
            BigInteger significand = magnitude >> discarded;
            if (discarded != 0)
            {
                BigInteger remainder = magnitude - (significand << discarded);
                BigInteger midpoint = BigInteger.One << (discarded - 1);
                if (remainder > midpoint || remainder == midpoint && !significand.IsEven) significand++;
            }
            double rounded = Math.ScaleB((double)significand, discarded + exponent);
            return integer.Sign < 0 ? -rounded : rounded;
        }

        public IValue this[IValue key]
        {
            get
            {
                // The methods are on Number.prototype, which scripts can add to (see Realm).
                if (key is StringValue or SymbolValue) return Realm.Current.NumberPrototype.Get(key, this);
                return UndefinedValue.Instance;
            }
            set
            {
                throw new Exception("Numbers have no settable properties");
            }
        }
        public bool Equals(NumberValue? other) => other is not null && Value == other.Value;
        public override bool Equals(object? obj) => Equals(obj as NumberValue);
        public override int GetHashCode() => Value.GetHashCode();
        /// <summary>The number as a result is shown: as <see cref="Format"/>, except that -0 shows as <c>-0</c>, as a console shows it.</summary>
        public override string ToString() => Value == 0 && double.IsNegative(Value) ? "-0" : Format(Value);

        /// <summary>
        /// Formats a number the way JavaScript does, whatever the host's culture: NaN, Infinity and -Infinity by name,
        /// otherwise the shortest digits that round-trip, written out in full
        /// between 1e-7 and 1e21 (<c>0.000001</c>, <c>100000000000000000000</c>) and in exponent form outside that
        /// range (<c>1e-7</c>, <c>1e+21</c>).
        /// </summary>
        public static string Format(double value)
        {
            if (double.IsNaN(value)) return "NaN";
            if (double.IsPositiveInfinity(value)) return "Infinity";
            if (double.IsNegativeInfinity(value)) return "-Infinity";
            if (value == 0) return "0";

            string sign = value < 0 ? "-" : "";
            // "R" gives the shortest round-trip digits, e.g. "1.5E-07", "0.0001", "123.45" or "1E+21".
            string text = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
            int exponent = 0;
            int e = text.IndexOfAny(new[] { 'E', 'e' });
            if (e >= 0)
            {
                exponent = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture);
                text = text[..e];
            }

            int dot = text.IndexOf('.');
            string integerPart = dot < 0 ? text : text[..dot];
            string digits = integerPart + (dot < 0 ? "" : text[(dot + 1)..]);
            // value = 0.digits × 10^n
            int n = integerPart.Length + exponent;

            int leadingZeros = 0;
            while (leadingZeros < digits.Length - 1 && digits[leadingZeros] == '0') leadingZeros++;
            digits = digits[leadingZeros..].TrimEnd('0');
            n -= leadingZeros;
            int k = digits.Length;

            // The rules of JavaScript's Number::toString.
            if (k <= n && n <= 21) return sign + digits + new string('0', n - k);
            if (0 < n && n <= 21) return sign + digits[..n] + "." + digits[n..];
            if (-6 < n && n <= 0) return sign + "0." + new string('0', -n) + digits;

            int exponentValue = n - 1;
            string exponentText = (exponentValue >= 0 ? "+" : "-") + Math.Abs(exponentValue).ToString(CultureInfo.InvariantCulture);
            return sign + digits[..1] + (k > 1 ? "." + digits[1..] : "") + "e" + exponentText;
        }
        public bool Equals(IValue? other) => Equals(other as NumberValue);
    }
}

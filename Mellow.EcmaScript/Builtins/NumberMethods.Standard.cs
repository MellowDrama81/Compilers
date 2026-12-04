using System.Globalization;
using System.Numerics;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

public static partial class NumberMethods
{
    private static readonly BigInteger decimalUnit = BigInteger.Pow(5, NumberValue.SubnormalExponent);
    private static readonly BigInteger midpointDenominator = BigInteger.One << (NumberValue.SubnormalExponent + 1);
    private const string radixDigits = "0123456789abcdefghijklmnopqrstuvwxyz";

    private static IValue StandardFixed(double number, IValue digits)
    {
        double fraction = Operations.ToIntegerOrInfinity(digits);
        if (fraction is < 0 or > 100) throw EnvironmentRecord.Error("RangeError", "Invalid precision for toFixed");
        if (!double.IsFinite(number) || Math.Abs(number) >= 1e21) return new StringValue(NumberValue.Format(number));
        return new StringValue(FixedDecimal(ExactDecimal(number).Round((int)fraction, 1, "halfExpand")));
    }

    private static IValue StandardDecimal(double number, IValue digits, bool exponential)
    {
        bool omitted = digits is UndefinedValue;
        if (omitted && !exponential) return new StringValue(NumberValue.Format(number));
        double precision = omitted ? 0 : Operations.ToIntegerOrInfinity(digits);
        if (!double.IsFinite(number)) return new StringValue(NumberValue.Format(number));
        if (!omitted && (precision < (exponential ? 0 : 1) || precision > 100))
            throw EnvironmentRecord.Error("RangeError", "Invalid decimal precision");

        if (omitted)
        {
            IntlMathematicalValue shortest = IntlMathematicalValue.From(new NumberValue(number + 0.0));
            return new StringValue(Scientific(shortest.TrimTo(-308)));
        }

        IntlMathematicalValue exact = ExactDecimal(number);
        int significant = (int)precision + (exponential ? 1 : 0);
        int initialMagnitude = exact.Magnitude;
        IntlMathematicalValue rounded = exact.Round(significant - initialMagnitude - 1, 1, "halfExpand");
        int magnitude = rounded.Magnitude;
        if (magnitude != initialMagnitude) rounded = rounded.Round(significant - magnitude - 1, 1, "halfExpand");
        return new StringValue(exponential || magnitude < -6 || magnitude >= significant ? Scientific(rounded) : FixedDecimal(rounded));
    }

    private static IntlMathematicalValue ExactDecimal(double number) => new(
        NumberValue.ExactBinaryUnits(Math.Abs(number)) * decimalUnit, NumberValue.SubnormalExponent, number < 0);

    private static string FixedDecimal(IntlMathematicalValue value)
    {
        (BigInteger whole, BigInteger fraction, int visible) = value.Parts();
        return (value.Negative ? "-" : "") + whole.ToString(CultureInfo.InvariantCulture) +
            (visible == 0 ? "" : "." + fraction.ToString(CultureInfo.InvariantCulture).PadLeft(visible, '0'));
    }

    private static string Scientific(IntlMathematicalValue value)
    {
        int magnitude = value.Magnitude;
        IntlMathematicalValue normalized = value with { Scale = value.Scale + magnitude };
        return FixedDecimal(normalized) + "e" + (magnitude >= 0 ? "+" : "") + magnitude.ToString(CultureInfo.InvariantCulture);
    }

    private static IValue StandardRadix(double number, IValue argument)
    {
        double radixNumber = argument is UndefinedValue ? 10 : Operations.ToIntegerOrInfinity(argument);
        if (radixNumber is < 2 or > 36) throw EnvironmentRecord.Error("RangeError", "Invalid number radix");
        if (!double.IsFinite(number) || number == 0 || radixNumber == 10) return new StringValue(NumberValue.Format(number));
        int radix = (int)radixNumber;
        double magnitude = Math.Abs(number);
        BigInteger exact = NumberValue.ExactBinaryUnits(magnitude);
        if (magnitude == Math.Truncate(magnitude))
            return new StringValue((number < 0 ? "-" : "") + RadixDigits(exact >> NumberValue.SubnormalExponent, radix));

        // Use the smallest fractional length whose nearest radix numeral rounds back to this double.
        BigInteger lower = exact + NumberValue.ExactBinaryUnits(Math.BitDecrement(magnitude));
        BigInteger upper = exact + NumberValue.ExactBinaryUnits(Math.BitIncrement(magnitude));
        BigInteger scaled = exact << 1;
        bool includesMidpoints = (BitConverter.DoubleToUInt64Bits(magnitude) & 1) == 0;
        for (int places = 0; ; places++)
        {
            BigInteger nearest = BigInteger.DivRem(scaled, midpointDenominator, out BigInteger remainder);
            int half = (remainder << 1).CompareTo(midpointDenominator);
            if (half > 0 || half == 0 && !nearest.IsEven) nearest++;
            BigInteger represented = nearest * midpointDenominator;
            if (represented > lower && represented < upper || includesMidpoints && (represented == lower || represented == upper))
            {
                string digits = RadixDigits(nearest, radix).PadLeft(places + 1, '0');
                string numeral = places == 0 ? digits : digits.Insert(digits.Length - places, ".");
                return new StringValue(number < 0 ? "-" + numeral : numeral);
            }
            lower *= radix;
            upper *= radix;
            scaled *= radix;
        }
    }

    private static string RadixDigits(BigInteger value, int radix)
    {
        List<char> digits = [];
        do
        {
            value = BigInteger.DivRem(value, radix, out BigInteger place);
            digits.Add(radixDigits[(int)place]);
        } while (!value.IsZero);
        digits.Reverse();
        return new string(digits.ToArray());
    }
}

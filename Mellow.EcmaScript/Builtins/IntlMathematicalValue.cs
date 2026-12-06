using System.Globalization;
using System.Numerics;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal readonly record struct IntlMathematicalValue(BigInteger Coefficient, int Scale, bool Negative,
    IntlMathematicalValue.ValueKind Kind = IntlMathematicalValue.ValueKind.Finite)
{
    internal enum ValueKind { Finite, Infinity, NaN }
    internal bool IsFinite => Kind == ValueKind.Finite;
    internal bool IsZero => IsFinite && Coefficient.IsZero;
    internal int Magnitude => Coefficient.IsZero ? 0 : Coefficient.ToString(CultureInfo.InvariantCulture).Length - 1 - Scale;

    internal static IntlMathematicalValue From(IValue value)
    {
        IValue primitive = Conversions.ToPrimitive(value, PrimitiveHint.Number);
        if (primitive is BigIntValue exact) return new(BigInteger.Abs(exact.Value), 0, exact.Value.Sign < 0);
        if (primitive is StringValue or CharacterValue)
        {
            string text = Operations.TrimNumericText(primitive.AsString());
            if (text.Length == 0) return new(0, 0, false);
            if (text.Length > 2 && text[0] == '0' && "bBoOxX".Contains(text[1]))
            {
                if (BigIntConstructor.Parse(text) is not BigInteger integer) return new(0, 0, false, ValueKind.NaN);
                long bits = integer.GetBitLength();
                return bits > 1024 || bits == 1024 && double.IsInfinity(NumberValue.RoundBinaryInteger(integer))
                    ? new(0, 0, false, ValueKind.Infinity) : new(integer, 0, false);
            }
            if (text is "Infinity" or "+Infinity" or "-Infinity") return new(0, 0, text[0] == '-', ValueKind.Infinity);
            return ParseDecimal(text);
        }
        double number = Operations.ToArithmetic(primitive).AsDouble();
        if (double.IsNaN(number)) return new(0, 0, false, ValueKind.NaN);
        if (double.IsInfinity(number)) return new(0, 0, double.IsNegative(number), ValueKind.Infinity);
        return ParseDecimal(number.ToString("R", CultureInfo.InvariantCulture));
    }

    private static IntlMathematicalValue ParseDecimal(string text)
    {
        int exponentIndex = text.IndexOfAny(['e', 'E']);
        ReadOnlySpan<char> mantissa = text.AsSpan(0, exponentIndex < 0 ? text.Length : exponentIndex);
        bool negative = !mantissa.IsEmpty && mantissa[0] == '-';
        if (!mantissa.IsEmpty && mantissa[0] is '-' or '+') mantissa = mantissa[1..];
        int point = mantissa.IndexOf('.');
        string digits = point < 0 ? mantissa.ToString() : string.Concat(mantissa[..point], mantissa[(point + 1)..]);
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit) ||
            !BigInteger.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out BigInteger coefficient))
            return new(0, 0, false, ValueKind.NaN);
        int exponent = 0;
        if (exponentIndex >= 0)
        {
            ReadOnlySpan<char> exponentText = text.AsSpan(exponentIndex + 1);
            ReadOnlySpan<char> exponentDigits = exponentText;
            if (!exponentDigits.IsEmpty && exponentDigits[0] is '+' or '-') exponentDigits = exponentDigits[1..];
            if (exponentDigits.IsEmpty || exponentDigits.ContainsAnyExceptInRange('0', '9'))
                return new(0, 0, false, ValueKind.NaN);
            if (!int.TryParse(exponentText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
                exponent = exponentText[0] == '-' ? int.MinValue : int.MaxValue;
        }
        if (coefficient.IsZero) return new(0, 0, negative);
        long scale = (point < 0 ? 0 : mantissa.Length - point - 1L) - exponent;
        long size = coefficient.ToString(CultureInfo.InvariantCulture).Length - scale;
        if (size > 309) return new(0, 0, negative, ValueKind.Infinity);
        if (size < -323) return new(0, 0, negative);
        // Use binary64 only to classify the boundary values. Formatting retains the original finite decimal.
        if (size is 309 or -323)
        {
            double rounded = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (double.IsInfinity(rounded)) return new(0, 0, negative, ValueKind.Infinity);
            if (rounded == 0) return new(0, 0, negative);
        }
        return new(coefficient, (int)scale, negative);
    }

    internal IntlMathematicalValue Round(int scale, int increment, string mode)
    {
        if (!IsFinite) return this;
        int difference = Scale - scale;
        BigInteger denominator = increment;
        BigInteger numerator = Coefficient;
        if (difference > 0) denominator *= Power(difference);
        else if (difference < 0) numerator *= Power(-difference);
        BigInteger quotient = BigInteger.DivRem(numerator, denominator, out BigInteger remainder);
        if (!remainder.IsZero && RoundUp(quotient, remainder, denominator, mode)) quotient++;
        return new(quotient * increment, scale, Negative);
    }

    private bool RoundUp(BigInteger quotient, BigInteger remainder, BigInteger denominator, string mode)
    {
        if (mode == "ceil") return !Negative;
        if (mode == "floor") return Negative;
        if (mode == "expand") return true;
        if (mode == "trunc") return false;
        int tie = (remainder * 2).CompareTo(denominator);
        if (tie != 0) return tie > 0;
        return mode switch
        {
            "halfCeil" => !Negative,
            "halfFloor" => Negative,
            "halfTrunc" => false,
            "halfEven" => !quotient.IsEven,
            _ => true,
        };
    }

    internal IntlMathematicalValue TrimTo(int minimumScale)
    {
        BigInteger coefficient = Coefficient;
        int scale = Scale;
        if (coefficient.IsZero) return this with { Scale = minimumScale };
        while (scale > minimumScale && (coefficient % 10).IsZero)
        {
            coefficient /= 10;
            scale--;
        }
        return this with { Coefficient = coefficient, Scale = scale };
    }

    internal (BigInteger Whole, BigInteger Fraction, int Visible) Parts()
    {
        if (Scale <= 0) return (Coefficient * Power(-Scale), BigInteger.Zero, 0);
        BigInteger whole = BigInteger.DivRem(Coefficient, Power(Scale), out BigInteger fraction);
        return (whole, fraction, Scale);
    }

    internal int CompareTo(IntlMathematicalValue other)
    {
        if (IsZero && other.IsZero) return 0;
        if (Negative != other.Negative) return Negative ? -1 : 1;
        int comparison;
        if (IsFinite && other.IsFinite)
            comparison = Scale >= other.Scale ? Coefficient.CompareTo(other.Coefficient * Power(Scale - other.Scale)) :
                (Coefficient * Power(other.Scale - Scale)).CompareTo(other.Coefficient);
        else comparison = IsFinite == other.IsFinite ? 0 : IsFinite ? -1 : 1;
        return Negative ? -comparison : comparison;
    }

    internal static BigInteger Power(int scale) => BigInteger.Pow(10, scale);
}

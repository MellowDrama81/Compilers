using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private sealed record Digits(int MinimumInteger, int? MinimumFraction, int? MaximumFraction,
        int? MinimumSignificant, int? MaximumSignificant, int RoundingIncrement, string RoundingMode,
        string RoundingPriority, string TrailingZeroDisplay)
    {
        internal IntlMathematicalValue Round(IntlMathematicalValue value)
        {
            if (!value.IsFinite) return value;
            int significantScale = MaximumSignificant is int precision ? precision - 1 - value.Magnitude : int.MinValue;
            int fractionScale = MaximumFraction ?? int.MinValue;
            bool significant = MaximumSignificant.HasValue && (!MaximumFraction.HasValue ||
                (RoundingPriority == "morePrecision" ? significantScale >= fractionScale : significantScale < fractionScale));
            IntlMathematicalValue rounded;
            if (significant)
            {
                rounded = value.Round(significantScale, RoundingIncrement, RoundingMode);
                int lower = Math.Max(0, MinimumSignificant!.Value - 1 - rounded.Magnitude);
                rounded = rounded.TrimTo(lower);
            }
            else rounded = value.Round(fractionScale, RoundingIncrement, RoundingMode).TrimTo(MinimumFraction!.Value);
            return TrailingZeroDisplay == "stripIfInteger" && rounded.Parts().Fraction.IsZero
                ? rounded.TrimTo(0) : rounded;
        }

        internal IEnumerable<(string, IValue)> PrecisionProperties()
        {
            yield return ("minimumIntegerDigits", new IntegerValue(MinimumInteger));
            if (MinimumFraction is int fraction && MaximumFraction is int maximumFraction)
            {
                yield return ("minimumFractionDigits", new IntegerValue(fraction));
                yield return ("maximumFractionDigits", new IntegerValue(maximumFraction));
            }
            if (MinimumSignificant is int significant && MaximumSignificant is int maximumSignificant)
            {
                yield return ("minimumSignificantDigits", new IntegerValue(significant));
                yield return ("maximumSignificantDigits", new IntegerValue(maximumSignificant));
            }
        }

        internal IEnumerable<(string, IValue)> RoundingProperties()
        {
            yield return ("roundingIncrement", new IntegerValue(RoundingIncrement));
            yield return ("roundingMode", new StringValue(RoundingMode));
            yield return ("roundingPriority", new StringValue(RoundingPriority));
            yield return ("trailingZeroDisplay", new StringValue(TrailingZeroDisplay));
        }
    }

    private static Digits DigitOptions(IValue options, int fractionMin, int fractionMax, string notation)
    {
        int minInteger = NumberOption(options, "minimumIntegerDigits", 1, 21) ?? 1;
        IValue mnfd = IntlLocaleId.Read(options, "minimumFractionDigits");
        IValue mxfd = IntlLocaleId.Read(options, "maximumFractionDigits");
        IValue mnsd = IntlLocaleId.Read(options, "minimumSignificantDigits");
        IValue mxsd = IntlLocaleId.Read(options, "maximumSignificantDigits");
        int increment = NumberOption(options, "roundingIncrement", 1, 5000) ?? 1;
        if (increment is not (1 or 2 or 5 or 10 or 20 or 25 or 50 or 100 or 200 or 250 or 500 or 1000 or 2000 or 2500 or 5000))
            throw RangeError("Invalid rounding increment");
        string rounding = TextOption(options, "roundingMode", "ceil", "floor", "expand", "trunc", "halfCeil",
            "halfFloor", "halfExpand", "halfTrunc", "halfEven") ?? "halfExpand";
        string priority = TextOption(options, "roundingPriority", "auto", "morePrecision", "lessPrecision") ?? "auto";
        string zeros = TextOption(options, "trailingZeroDisplay", "auto", "stripIfInteger") ?? "auto";
        if (increment != 1) fractionMax = fractionMin;
        bool significant = mnsd is not UndefinedValue || mxsd is not UndefinedValue;
        bool fraction = mnfd is not UndefinedValue || mxfd is not UndefinedValue;
        int? minSignificant = null;
        int? maxSignificant = null;
        int? minFraction = null;
        int? maxFraction = null;
        if (priority != "auto" || significant)
        {
            minSignificant = DigitsOption(mnsd, 1, 21) ?? 1;
            maxSignificant = DigitsOption(mxsd, minSignificant.Value, 21) ?? 21;
        }
        if (priority != "auto" || !significant && (fraction || notation != "compact"))
        {
            int? min = DigitsOption(mnfd, 0, 100);
            int? max = DigitsOption(mxfd, 0, 100);
            minFraction = min ?? (max.HasValue ? Math.Min(max.Value, fractionMin) : fractionMin);
            maxFraction = max ?? Math.Max(fractionMax, minFraction.Value);
            if (minFraction > maxFraction) throw RangeError("Invalid fraction digit bounds");
        }
        if (minFraction is null && minSignificant is null)
        {
            minFraction = maxFraction = 0;
            minSignificant = 1;
            maxSignificant = 2;
            priority = "morePrecision";
        }
        if (increment != 1)
        {
            if (minSignificant.HasValue) throw IntlLocaleId.TypeError("Rounding increments require fraction-digit rounding");
            if (minFraction != maxFraction) throw RangeError("Rounding increments require equal fraction digit bounds");
        }
        return new Digits(minInteger, minFraction, maxFraction, minSignificant, maxSignificant, increment, rounding, priority, zeros);
    }

    private static int? DigitsOption(IValue value, int min, int max)
    {
        if (value is UndefinedValue) return null;
        double number = Operations.ToArithmetic(value).AsDouble();
        if (double.IsNaN(number) || number < min || number > max) throw RangeError("Invalid number of digits");
        return (int)Math.Floor(number);
    }

    private static (IntlMathematicalValue Value, int Exponent) ScaleNotation(IntlMathematicalValue value, string notation, Digits digits,
        string language)
    {
        if (!value.IsFinite || notation == "standard") return (digits.Round(value), 0);
        int exponent = DrawExponent(value.Magnitude, notation, language);
        IntlMathematicalValue rounded = digits.Round(value with { Scale = value.Scale + exponent });
        int updated = rounded.IsZero ? exponent : DrawExponent(rounded.Magnitude + exponent, notation, language);
        if (updated != exponent) rounded = digits.Round(value with { Scale = value.Scale + updated });
        return (rounded, updated);
    }

    private static int DrawExponent(int magnitude, string notation, string language)
    {
        if (notation == "scientific") return magnitude;
        if (notation == "engineering") return (int)Math.Floor(magnitude / 3d) * 3;
        int step = language is "zh" or "ja" or "ko" ? 4 : 3;
        return Math.Clamp(magnitude / step * step, 0, 12);
    }
}

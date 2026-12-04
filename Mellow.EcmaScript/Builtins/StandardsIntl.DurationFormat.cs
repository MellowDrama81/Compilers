using System.Numerics;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private static readonly string[] durationUnits = ["year", "month", "week", "day", "hour", "minute", "second",
        "millisecond", "microsecond", "nanosecond"];
    private static readonly int[] durationReadOrder = [3, 4, 8, 7, 5, 1, 9, 6, 2, 0];

    private void AddDurationFormat()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("DurationFormat", 0, prototype, (args, actualPrototype) => new DurationFormatValue(actualPrototype,
            DurationOptions(Arguments.Get(args, 0), Arguments.Get(args, 1))));
        Method(prototype, "format", 1, (receiver, args) => FormatText(DurationParts(RequireDuration(receiver).Options,
            ReadDuration(Arguments.Get(args, 0)))));
        Method(prototype, "formatToParts", 1, (receiver, args) => AsParts(DurationParts(RequireDuration(receiver).Options,
            ReadDuration(Arguments.Get(args, 0)))));
        Method(prototype, "resolvedOptions", 0, (receiver, _) =>
        {
            DurationSettings format = RequireDuration(receiver).Options;
            List<(string, IValue)> properties = [("locale", Text(format.Locale)), ("numberingSystem", Text(format.NumberingSystem)),
                ("style", Text(format.Style))];
            for (int unit = 0; unit < durationUnits.Length; unit++)
            {
                string name = durationUnits[unit] + "s";
                UnitSettings setting = format.Units[unit];
                properties.Add((name, Text(setting.Style == "fractional" ? "numeric" : setting.Style)));
                properties.Add((name + "Display", Text(setting.Always ? "always" : "auto")));
            }
            if (format.FractionDigits is int digits) properties.Add(("fractionalDigits", new IntegerValue(digits)));
            return Record(properties.ToArray());
        });
    }

    private static DurationFormatValue RequireDuration(IValue receiver) => receiver as DurationFormatValue ??
        throw IntlLocaleId.TypeError("Intl.DurationFormat method called with an incompatible receiver");

    private static DurationSettings DurationOptions(IValue locales, IValue rawOptions)
    {
        IReadOnlyList<IntlLocaleId> localesList = IntlLocaleId.CanonicalizeList(locales);
        IValue options = Options(rawOptions, coerce: false);
        TextOption(options, "localeMatcher", "lookup", "best fit");
        NegotiatedLocale locale = new(localesList);
        string numbers = NumberingSystem(locale, TextOption(options, "numberingSystem"));
        string style = TextOption(options, "style", "long", "short", "narrow", "digital") ?? "short";
        UnitSettings[] settings = new UnitSettings[durationUnits.Length];
        string previous = "";
        string clock = IntlFormats.Read(locale.Base, "duration/hms") ?? "h:mm:ss";
        for (int unit = 0; unit < settings.Length; unit++)
        {
            string[] allowed = unit < 4 ? ["long", "short", "narrow"] :
                unit < 7 ? ["long", "short", "narrow", "numeric", "2-digit"] : ["long", "short", "narrow", "numeric"];
            string name = durationUnits[unit] + "s";
            string? requested = TextOption(options, name, allowed);
            string actual = requested ?? (style == "digital" ? unit < 4 ? "short" : "numeric" :
                previous is "numeric" or "2-digit" or "fractional" ? "numeric" : style);
            bool defaultDisplay = requested is not null ||
                style == "digital" && unit is >= 4 and <= 6 ||
                previous is "numeric" or "2-digit" or "fractional" && unit is 5 or 6;
            if (unit >= 7 && actual == "numeric")
            {
                actual = "fractional";
                defaultDisplay = false;
            }
            bool always = (TextOption(options, name + "Display", "auto", "always") ?? (defaultDisplay ? "always" : "auto")) == "always";
            if (actual == "fractional" && always || previous == "fractional" && actual != "fractional" ||
                IsNumericDuration(previous) && actual is not ("numeric" or "2-digit" or "fractional"))
                throw RangeError($"Invalid duration style for '{name}'");
            if (unit == 4 && IsNumericDuration(actual) && clock.Contains("hh", StringComparison.Ordinal)) actual = "2-digit";
            if (unit is 5 or 6 && IsNumericDuration(previous)) actual = "2-digit";
            settings[unit] = new UnitSettings(actual, always);
            if (unit is >= 4 and <= 8) previous = actual;
        }
        int? digits = NumberOption(options, "fractionalDigits", 0, 9);
        string separator1 = Between(clock, 'h', 'm');
        string separator2 = Between(clock, 'm', 's');
        return new DurationSettings(locale.Name, locale.Base, numbers, style, settings, digits, separator1, separator2,
            Symbols(locale.Base, numbers));

        static string Between(string pattern, char first, char second)
        {
            int start = pattern.LastIndexOf(first);
            int end = pattern.IndexOf(second);
            return start >= 0 && end > start + 1 ? pattern[(start + 1)..end] : ":";
        }
    }

    private static BigInteger[] ReadDuration(IValue input)
    {
        if (input is StringValue or CharacterValue) throw RangeError("A duration string is not supported");
        if (!PropertyAccess.IsObject(input)) throw IntlLocaleId.TypeError("A duration must be an object");
        bool any = false;
        BigInteger[] values = new BigInteger[durationUnits.Length];
        foreach (int index in durationReadOrder)
        {
            IValue value = IntlLocaleId.Read(input, durationUnits[index] + "s");
            if (value is UndefinedValue) continue;
            any = true;
            double number = Operations.ToArithmetic(value).AsDouble();
            if (!double.IsFinite(number) || number != Math.Truncate(number)) throw RangeError("Duration fields must be integers");
            values[index] = new BigInteger(number);
        }
        if (!any) throw IntlLocaleId.TypeError("At least one duration field must be present");
        int sign = values.FirstOrDefault(value => !value.IsZero).Sign;
        if (values.Any(value => value.Sign != 0 && value.Sign != sign)) throw RangeError("Duration fields must have a common sign");
        BigInteger max = BigInteger.One << 32;
        if (values.Take(3).Any(value => BigInteger.Abs(value) >= max))
            throw RangeError("The duration exceeds the supported range");
        BigInteger seconds = values[3] * 86400 + values[4] * 3600 + values[5] * 60 + values[6];
        BigInteger nanos = seconds * 1000000000 + values[7] * 1000000 + values[8] * 1000 + values[9];
        if (BigInteger.Abs(nanos) >= (BigInteger.One << 53) * 1000000000)
            throw RangeError("The duration exceeds the supported range");
        return values;
    }

    private static IReadOnlyList<FormatPart> DurationParts(DurationSettings format, BigInteger[] duration)
    {
        bool needsMinus = duration.Any(value => value.Sign < 0);
        List<IReadOnlyList<FormatPart>> elements = [];
        for (int index = 0; index < format.Units.Length; index++)
        {
            UnitSettings unit = format.Units[index];
            if (IsNumericDuration(unit.Style))
            {
                List<FormatPart> clock = [];
                bool hours = index == 4 && (!duration[4].IsZero || format.Units[4].Always);
                IntlMathematicalValue seconds = UnitValue(6);
                bool showSeconds = !seconds.IsZero || format.Units[6].Always;
                bool minutes = index <= 5 && (!duration[5].IsZero || format.Units[5].Always || hours && showSeconds);
                if (hours) clock.AddRange(Numeric(4, UnitValue(4), grouping: false));
                if (minutes)
                {
                    if (hours) clock.Add(new FormatPart("literal", format.HourSeparator));
                    clock.AddRange(Numeric(5, UnitValue(5), grouping: false, minimum: hours ? 2 : 1));
                }
                if (showSeconds)
                {
                    if (minutes) clock.Add(new FormatPart("literal", format.MinuteSeparator));
                    clock.AddRange(Numeric(6, seconds, grouping: false, minimum: minutes ? 2 : 1));
                }
                if (clock.Count != 0) elements.Add(clock);
                break;
            }

            IntlMathematicalValue value = UnitValue(index);
            if (unit.Always || !value.IsZero)
            {
                string key = durationUnits[index];
                IntlMathematicalValue rounded = Rounded(index, value);
                string plural = PluralCategory(format.BaseLocale, ordinal: false, rounded);
                elements.Add(UnitParts(format.BaseLocale, key, unit.Style, plural, Numeric(index, value, grouping: true))
                    .Select(part => part with { Unit = key }).ToArray());
            }
            if (index + 1 < format.Units.Length && format.Units[index + 1].Style == "fractional") break;
        }
        return JoinUnitList(elements, format.BaseLocale, format.Style == "digital" ? "short" : format.Style);

        IntlMathematicalValue UnitValue(int index)
        {
            BigInteger coefficient = BigInteger.Abs(duration[index]);
            int scale = 0;
            for (int next = index + 1; next < format.Units.Length && format.Units[next].Style == "fractional"; next++)
            {
                coefficient = coefficient * 1000 + BigInteger.Abs(duration[next]);
                scale += 3;
            }
            return new IntlMathematicalValue(coefficient, scale, false);
        }

        IntlMathematicalValue Rounded(int index, IntlMathematicalValue value)
        {
            bool fractional = index + 1 < format.Units.Length && format.Units[index + 1].Style == "fractional";
            if (!fractional) return value;
            return value.Round(format.FractionDigits ?? 9, 1, "trunc").TrimTo(format.FractionDigits ?? 0);
        }

        List<FormatPart> Numeric(int index, IntlMathematicalValue value, bool grouping, int minimum = 1)
        {
            int digits = format.Units[index].Style == "2-digit" ? 2 : minimum;
            List<FormatPart> parts = NumberParts(Rounded(index, value), format.Symbols, digits, grouping);
            if (needsMinus)
            {
                parts.Insert(0, new FormatPart("minusSign", format.Symbols.Minus));
                needsMinus = false;
            }
            return parts.Select(part => part with { Unit = durationUnits[index] }).ToList();
        }
    }

    private static bool IsNumericDuration(string style) => style is "numeric" or "2-digit";

    private static IReadOnlyList<FormatPart> JoinUnitList(List<IReadOnlyList<FormatPart>> elements, string locale, string style)
    {
        if (elements.Count == 0) return [];
        IReadOnlyList<FormatPart> result = elements[^1];
        string key = style == "long" ? "unit" : "unit-" + style;
        for (int index = elements.Count - 2; index >= 0; index--)
        {
            string slot = elements.Count == 2 ? "2" : index == 0 ? "start" : index == elements.Count - 2 ? "end" : "middle";
            string pattern = IntlFormats.Read(locale, $"list/{key}/{slot}") ?? "{0}, {1}";
            result = Insert(pattern, elements[index], result);
        }
        return result;
    }

    private sealed record UnitSettings(string Style, bool Always);
    private sealed record DurationSettings(string Locale, string BaseLocale, string NumberingSystem, string Style,
        UnitSettings[] Units, int? FractionDigits, string HourSeparator, string MinuteSeparator, NumberSymbols Symbols);
    private sealed class DurationFormatValue(IValue prototype, DurationSettings options) : ObjectValue(prototype)
    {
        internal DurationSettings Options { get; } = options;
    }
}

using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private void AddNumberFormat()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("NumberFormat", 0, prototype, (args, actualPrototype) => new NumberFormatValue(actualPrototype,
            ReadNumberFormat(Arguments.Get(args, 0), Arguments.Get(args, 1))), callable: true, legacy: true);
        Getter(prototype, "format", receiver =>
        {
            NumberFormatValue format = RequireNumberFormat(receiver, unwrap: true);
            return format.BoundFormat ??= new NativeFunction("", (_, args) => FormatText(FormattedNumber(format.Options,
                IntlMathematicalValue.From(Arguments.Get(args, 0))))) { Arity = 1 }.InRealm(realm);
        });
        Method(prototype, "formatToParts", 1, (receiver, args) =>
            AsParts(FormattedNumber(RequireNumberFormat(receiver).Options, IntlMathematicalValue.From(Arguments.Get(args, 0)))));
        Method(prototype, "formatRange", 2, (receiver, args) => FormatText(NumberRange(RequireNumberFormat(receiver).Options, args)));
        Method(prototype, "formatRangeToParts", 2, (receiver, args) => AsParts(NumberRange(RequireNumberFormat(receiver).Options, args)));
        Method(prototype, "resolvedOptions", 0, (receiver, _) => NumberFormatOptions(RequireNumberFormat(receiver, unwrap: true).Options));
    }

    internal static StringValue NumberToLocaleString(IValue number, IValue locales, IValue options) =>
        FormatText(FormattedNumber(ReadNumberFormat(locales, options), IntlMathematicalValue.From(number)));

    private static NumberFormatValue RequireNumberFormat(IValue receiver, bool unwrap = false) => receiver as NumberFormatValue ??
        (unwrap ? UnwrapLegacy(receiver, "NumberFormat") as NumberFormatValue : null) ??
        throw IntlLocaleId.TypeError("Intl.NumberFormat method called with an incompatible receiver");

    private static NumberSettings ReadNumberFormat(IValue locales, IValue rawOptions)
    {
        IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(locales);
        IValue options = Options(rawOptions, coerce: true);
        TextOption(options, "localeMatcher", "lookup", "best fit");
        NegotiatedLocale locale = new(requested);
        string system = NumberingSystem(locale, TextOption(options, "numberingSystem"));
        string style = TextOption(options, "style", "decimal", "percent", "currency", "unit") ?? "decimal";
        string? currency = TextOption(options, "currency");
        if (currency is null && style == "currency") throw IntlLocaleId.TypeError("A currency code is required");
        if (currency is not null && (currency.Length != 3 || !currency.All(char.IsAsciiLetter))) throw RangeError("Invalid currency code");
        currency = currency?.ToUpperInvariant();
        string currencyDisplay = TextOption(options, "currencyDisplay", "code", "symbol", "narrowSymbol", "name") ?? "symbol";
        string currencySign = TextOption(options, "currencySign", "standard", "accounting") ?? "standard";
        string? unit = TextOption(options, "unit");
        if (unit is null && style == "unit") throw IntlLocaleId.TypeError("A unit identifier is required");
        if (unit is not null && !ValidUnit(unit)) throw RangeError("Invalid unit identifier");
        string unitDisplay = TextOption(options, "unitDisplay", "short", "narrow", "long") ?? "short";
        string notation = TextOption(options, "notation", "standard", "scientific", "engineering", "compact") ?? "standard";
        int currencyDigits = style == "currency" && notation == "standard"
            ? Data.CurrencyFractions.GetValueOrDefault(currency!, 2) : 0;
        int maximum = style == "currency" && notation == "standard" ? currencyDigits : style == "percent" ? 0 : 3;
        Digits digits = DigitOptions(options, currencyDigits, maximum, notation);
        string compact = TextOption(options, "compactDisplay", "short", "long") ?? "short";
        string groupingDefault = notation == "compact" ? "min2" : "auto";
        IValue groupingOption = IntlLocaleId.Read(options, "useGrouping");
        string grouping = groupingOption switch
        {
            UndefinedValue => groupingDefault,
            BooleanValue { Value: true } => "always",
            _ when !groupingOption.AsBool() => "false",
            _ => groupingOption.AsString(),
        };
        if (groupingOption is not BooleanValue && groupingOption.AsBool() && grouping is "true" or "false") grouping = groupingDefault;
        if (grouping is not ("false" or "auto" or "always" or "min2")) throw RangeError("Invalid useGrouping option");
        string sign = TextOption(options, "signDisplay", "auto", "never", "always", "exceptZero", "negative") ?? "auto";
        return new NumberSettings(locale.Name, locale.Base, system, style, currency, currencyDisplay, currencySign, unit, unitDisplay,
            notation, compact, grouping, sign, digits, Symbols(locale.Base, system));
    }

    private static bool ValidUnit(string unit)
    {
        string[] parts = unit.Split("-per-", StringSplitOptions.None);
        return parts.Length is 1 or 2 && parts.All(part => sanctionedUnits.Contains(part, StringComparer.Ordinal));
    }

    private static IValue NumberFormatOptions(NumberSettings format)
    {
        List<(string, IValue)> properties = [("locale", Text(format.Locale)), ("numberingSystem", Text(format.NumberingSystem)),
            ("style", Text(format.Style))];
        if (format.Style == "currency")
        {
            properties.Add(("currency", Text(format.Currency)));
            properties.Add(("currencyDisplay", Text(format.CurrencyDisplay)));
            properties.Add(("currencySign", Text(format.CurrencySign)));
        }
        if (format.Style == "unit")
        {
            properties.Add(("unit", Text(format.Unit)));
            properties.Add(("unitDisplay", Text(format.UnitDisplay)));
        }
        properties.AddRange(format.Digits.PrecisionProperties());
        properties.Add(("useGrouping", format.Grouping == "false" ? BooleanValue.False : Text(format.Grouping)));
        properties.Add(("notation", Text(format.Notation)));
        if (format.Notation == "compact") properties.Add(("compactDisplay", Text(format.CompactDisplay)));
        properties.Add(("signDisplay", Text(format.SignDisplay)));
        properties.AddRange(format.Digits.RoundingProperties());
        return Record(properties.ToArray());
    }

    private static IReadOnlyList<FormatPart> NumberRange(NumberSettings format, IReadOnlyList<IValue> args)
    {
        if (Arguments.IsMissing(args, 0) || Arguments.IsMissing(args, 1))
            throw IntlLocaleId.TypeError("Intl.NumberFormat requires both range endpoints");
        IntlMathematicalValue start = IntlMathematicalValue.From(args[0]);
        IntlMathematicalValue end = IntlMathematicalValue.From(args[1]);
        if (start.Kind == IntlMathematicalValue.ValueKind.NaN || end.Kind == IntlMathematicalValue.ValueKind.NaN)
            throw RangeError("A number range cannot contain NaN");
        IReadOnlyList<FormatPart> first = FormattedNumber(format, start);
        IReadOnlyList<FormatPart> last = FormattedNumber(format, end);
        if (first.SequenceEqual(last))
        {
            string approximate = IntlFormats.Read(format.BaseLocale, $"number/symbol/{format.NumberingSystem}/approximatelySign") ?? "~";
            List<FormatPart> shared = [new FormatPart("approximatelySign", approximate, Source: "shared")];
            shared.AddRange(first.Select(part => part with { Source = "shared" }));
            return shared;
        }
        if (first.FirstOrDefault()?.Type == "plusSign" && first[0] == last.FirstOrDefault())
        {
            int prefix = 1;
            while (prefix < Math.Min(first.Count, last.Count) && first[prefix] == last[prefix] &&
                first[prefix].Type is "currency" or "literal") prefix++;
            last = last.Skip(prefix).ToArray();
        }
        if (format.Style == "currency" && first.LastOrDefault()?.Type == "currency" && first[^1] == last.LastOrDefault())
        {
            int tail = first.Count >= 2 && first[^2].Type == "literal" ? 2 : 1;
            IReadOnlyList<FormatPart> startParts = first.Take(first.Count - tail).ToArray();
            IReadOnlyList<FormatPart> endParts = last.Take(last.Count - tail).ToArray();
            return RangePattern(startParts, endParts).Concat(last.Skip(last.Count - tail).Select(part => part with { Source = "shared" })).ToArray();
        }
        return RangePattern(first, last).ToArray();

        IEnumerable<FormatPart> RangePattern(IReadOnlyList<FormatPart> startParts, IReadOnlyList<FormatPart> endParts)
        {
            string template = IntlFormats.Read(format.BaseLocale, $"number/misc/{format.NumberingSystem}/range") ??
                IntlFormats.Read(format.BaseLocale, "number/misc/latn/range") ?? "{0}–{1}";
            if (format.Style == "currency" && startParts.FirstOrDefault()?.Type == "currency" &&
                endParts.FirstOrDefault()?.Type == "currency" && template == "{0}–{1}") template = "{0} – {1}";
            return Insert(template, startParts.Select(part => part with { Source = "startRange" }).ToArray(),
                endParts.Select(part => part with { Source = "endRange" }).ToArray())
                .Select(part => part.Source is null ? part with { Source = "shared" } : part);
        }
    }

    private static IReadOnlyList<FormatPart> FormattedNumber(NumberSettings format, IntlMathematicalValue value)
    {
        if (value.IsFinite && format.Style == "percent") value = value with { Scale = value.Scale - 2 };
        (IntlMathematicalValue rounded, int exponent, string? compactPattern) = format.Notation == "compact"
            ? CompactNotation(format, value) : WithoutCompact(ScaleNotation(value, format.Notation, format.Digits, format.BaseLocale.Split('-')[0]));
        List<FormatPart> number = NumberParts(rounded, format.Symbols, format.Digits.MinimumInteger, format.Grouping != "false",
            format.Grouping == "always" ? 1 : Math.Max(format.Grouping == "min2" ? 2 : 1, format.Symbols.MinimumGroupDigits));
        string plural = PluralCategory(format.BaseLocale, ordinal: false, rounded, exponent);
        if (value.IsFinite && format.Notation is "scientific" or "engineering")
        {
            number.Add(new FormatPart("exponentSeparator", format.Symbols.Exponent));
            if (exponent < 0) number.Add(new FormatPart("exponentMinusSign", format.Symbols.Minus));
            number.Add(new FormatPart("exponentInteger", format.Symbols.Localize(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture))));
        }
        if (compactPattern is not null)
            number = FormatPattern(compactPattern, number, format.Symbols, "", compact: true).ToList();

        bool minus = rounded.Negative && format.SignDisplay switch
        {
            "never" => false, "negative" or "exceptZero" => !rounded.IsZero, _ => true,
        };
        bool plus = !rounded.Negative && (format.SignDisplay == "always" ||
            format.SignDisplay == "exceptZero" && !rounded.IsZero && rounded.Kind != IntlMathematicalValue.ValueKind.NaN);
        if (format.Style == "unit" || format.Style == "currency" && format.CurrencyDisplay == "name")
        {
            if (minus || plus) number.Insert(0, new FormatPart(minus ? "minusSign" : "plusSign", minus ? format.Symbols.Minus : format.Symbols.Plus));
            if (format.Style == "unit") return UnitParts(format.BaseLocale, format.Unit!, format.UnitDisplay, plural, number);
            string name = CurrencyValue(format, "displayName", plural);
            string template = IntlFormats.Read(format.BaseLocale, $"number/currencyName/{format.NumberingSystem}/{plural}") ??
                IntlFormats.Read(format.BaseLocale, $"number/currencyName/{format.NumberingSystem}/other") ?? "{0} {1}";
            return Insert(template, number, [new FormatPart("currency", name)]);
        }
        string pattern = NumberPattern(format, format.Style, "standard",
            format.Style == "currency" ? format.CurrencySign : "standard", "standard", "other") ??
            NumberPattern(format, format.Style, "standard", "standard", "standard", "other") ??
            (format.Style switch { "currency" => "¤#,##0.00", "percent" => "#,##0%", _ => "#,##0.###" });
        string[] forms = pattern.Split(';', 2);
        string selected = minus ? forms.Length == 2 ? forms[1] : "-" + forms[0] : plus ? "+" + forms[0] : forms[0];
        return FormatPattern(selected, number, format.Symbols, format.Style == "currency" ? CurrencyValue(format, "symbol", "other") : "");

        static (IntlMathematicalValue, int, string?) WithoutCompact((IntlMathematicalValue Value, int Exponent) value) =>
            (value.Value, value.Exponent, null);
    }

    private static (IntlMathematicalValue Rounded, int Exponent, string? Pattern) CompactNotation(
        NumberSettings format, IntlMathematicalValue value)
    {
        if (!value.IsFinite || value.IsZero) return (format.Digits.Round(value), 0, null);
        int initial = Math.Min(value.Magnitude, 14);
        int magnitude = initial;
        (int exponent, string? pattern) = Find(magnitude, "other");
        IntlMathematicalValue rounded = format.Digits.Round(value with { Scale = value.Scale + exponent });
        int roundedMagnitude = Math.Min(rounded.Magnitude + exponent, 14);
        if (roundedMagnitude > initial)
        {
            magnitude = roundedMagnitude;
            (exponent, pattern) = Find(magnitude, "other");
            rounded = format.Digits.Round(value with { Scale = value.Scale + exponent });
        }
        if (pattern is not null)
        {
            string plural = PluralCategory(format.BaseLocale, ordinal: false, rounded, exponent);
            (_, string? localized) = Find(magnitude, plural);
            if (localized is not null) pattern = localized;
        }
        return (rounded, exponent, pattern);

        (int, string?) Find(int size, string count)
        {
            for (int search = size; search >= 3; search--)
            {
                string mark = "1" + new string('0', search);
                string? candidate = NumberPattern(format, "decimal", format.CompactDisplay, "standard", mark, count, inheritRoot: false)
                    ?? (format.CompactDisplay == "long" ? NumberPattern(format, "decimal", "short", "standard", mark, count, inheritRoot: false) : null)
                    ?? NumberPattern(format, "decimal", format.CompactDisplay, "standard", mark, count);
                if (candidate is null) continue;
                if (candidate == "0") return (0, null);
                int required = candidate.Count(character => character == '0');
                if (required > 0) return (search - required + 1, candidate);
            }
            return (0, null);
        }
    }

    private static string? NumberPattern(NumberSettings format, string style, string width, string sign, string scale, string category,
        bool inheritRoot = true)
    {
        string? Read(string system, string plural) =>
            IntlFormats.Read(format.BaseLocale, $"number/pattern/{system}/{style}/{width}/{sign}/{scale}/{plural}", inheritRoot);
        return Read(format.NumberingSystem, category) ?? Read(format.NumberingSystem, "other") ??
            Read("latn", category) ?? Read("latn", "other");
    }

    private static string CurrencyValue(NumberSettings format, string property, string category)
    {
        string code = format.Currency!;
        if (format.CurrencyDisplay == "code") return code;
        string? alternative = property == "symbol" && format.CurrencyDisplay == "narrowSymbol" ? "narrow" : null;
        string? Read(string form) => IntlFormats.Read(format.BaseLocale, $"currency/{code}/{property}/{form}");
        return (alternative is null ? null : Read(alternative)) ?? Read(category) ?? Read("other") ?? Read("standard") ?? code;
    }

    private static IReadOnlyList<FormatPart> UnitParts(string locale, string unit, string width, string plural, IReadOnlyList<FormatPart> number)
    {
        string[] units = unit.Split("-per-", StringSplitOptions.None);
        string Pattern(string name, string category) => IntlFormats.Read(locale, $"unit/{width}/{name}/{category}") ??
            IntlFormats.Read(locale, $"unit/{width}/{name}/other") ?? "{0} " + name;
        if (units.Length == 2 && (Compound(width) ?? (width == "narrow" ? Compound("short") : null)) is string compound)
            return SplitUnitWhitespace(Insert(compound, number).Select(part =>
                part.Type == "literal" ? new FormatPart("unit", part.Value) : part));
        List<FormatPart> main = Insert(Pattern(units[0], plural), number).Select(part =>
            part.Type == "literal" ? new FormatPart("unit", part.Value) : part).ToList();
        if (units.Length == 1) return SplitUnitWhitespace(main);
        string? perUnit = IntlFormats.Read(locale, $"perUnit/{width}/{units[1]}");
        if (perUnit is not null)
            return SplitUnitWhitespace(Insert(perUnit, main).Select(part =>
                part.Type == "literal" ? new FormatPart("unit", part.Value) : part));
        string denominator = Pattern(units[1], "one").Replace("{0}", "", StringComparison.Ordinal).Trim();
        string per = IntlFormats.Read(locale, $"unit/{width}/per") ?? "{0}/{1}";
        return SplitUnitWhitespace(Insert(per, main, [new FormatPart("unit", denominator)]).Select(part =>
            part.Type == "literal" ? new FormatPart("unit", part.Value) : part));

        string? Compound(string style) => IntlFormats.Read(locale, $"unit/{style}/{unit}/{plural}") ??
            IntlFormats.Read(locale, $"unit/{style}/{unit}/other");
    }

    private static List<FormatPart> SplitUnitWhitespace(IEnumerable<FormatPart> parts)
    {
        List<FormatPart> result = [];
        foreach (FormatPart part in parts)
        {
            if (part.Type != "unit") { result.Add(part); continue; }
            int first = 0, end = part.Value.Length;
            while (first < end && char.IsWhiteSpace(part.Value[first])) first++;
            while (end > first && char.IsWhiteSpace(part.Value[end - 1])) end--;
            if (first > 0) result.Add(new FormatPart("literal", part.Value[..first]));
            if (first < end) result.Add(new FormatPart("unit", part.Value[first..end]));
            if (end < part.Value.Length) result.Add(new FormatPart("literal", part.Value[end..]));
        }
        return result;
    }

    private static IReadOnlyList<FormatPart> FormatPattern(string pattern, IReadOnlyList<FormatPart> number,
        NumberSymbols symbols, string currency, bool compact = false)
    {
        List<FormatPart> result = [];
        StringBuilder literal = new();
        bool quote = false;
        for (int index = 0; index < pattern.Length; index++)
        {
            char character = pattern[index];
            if (character == '\'')
            {
                if (index + 1 < pattern.Length && pattern[index + 1] == '\'') { literal.Append('\''); index++; }
                else quote = !quote;
                continue;
            }
            if (quote) { literal.Append(character); continue; }
            if (character is '#' or '0' or '@')
            {
                Flush();
                while (index + 1 < pattern.Length && pattern[index + 1] is '#' or '0' or '@' or ',' or '.') index++;
                result.AddRange(number);
            }
            else if (character is '¤' or '%' or '-' or '+')
            {
                Flush();
                if (character == '¤')
                {
                    // CLDR currencySpacing: a space separates a currency that ends in a letter from an adjacent digit,
                    // so NaN and \u221E get none.
                    string digits = string.Concat(number.Select(part => part.Value));
                    if (index > 0 && pattern[index - 1] is '0' or '#' && currency.Length > 0 && char.IsLetter(currency[0]) &&
                        digits.Length > 0 && char.IsDigit(digits[^1]))
                        result.Add(new FormatPart("literal", "\u00A0"));
                    result.Add(new FormatPart("currency", currency));
                    if (index + 1 < pattern.Length && pattern[index + 1] is '0' or '#' && currency.Length > 0 && char.IsLetter(currency[^1]) &&
                        digits.Length > 0 && char.IsDigit(digits[0]))
                        result.Add(new FormatPart("literal", "\u00A0"));
                }
                else if (character == '%') result.Add(new FormatPart("percentSign", symbols.Percent));
                else result.Add(new FormatPart(character == '+' ? "plusSign" : "minusSign", character == '+' ? symbols.Plus : symbols.Minus));
            }
            else literal.Append(character);
        }
        Flush();
        return result;

        void Flush()
        {
            if (literal.Length == 0) return;
            string text = literal.ToString();
            literal.Clear();
            if (!compact) { result.Add(new FormatPart("literal", text)); return; }
            string core = text.Trim();
            int spacing = text.IndexOf(core, StringComparison.Ordinal);
            if (core.Length == 0) result.Add(new FormatPart("literal", text));
            else
            {
                if (spacing > 0) result.Add(new FormatPart("literal", text[..spacing]));
                result.Add(new FormatPart("compact", core));
                if (spacing + core.Length < text.Length) result.Add(new FormatPart("literal", text[(spacing + core.Length)..]));
            }
        }
    }

    private sealed record NumberSettings(string Locale, string BaseLocale, string NumberingSystem, string Style, string? Currency,
        string CurrencyDisplay, string CurrencySign, string? Unit, string UnitDisplay, string Notation, string CompactDisplay,
        string Grouping, string SignDisplay, Digits Digits, NumberSymbols Symbols);

    private sealed class NumberFormatValue(IValue prototype, NumberSettings options) : ObjectValue(prototype)
    {
        internal NumberSettings Options { get; } = options;
        internal NativeFunction? BoundFormat { get; set; }
    }
}

using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private sealed record FormatPart(string Type, string Value, string? Unit = null, string? Source = null);

    private static ListValue AsParts(IEnumerable<FormatPart> parts) => new(parts.Select(part =>
    {
        ObjectValue item = Record(("type", Text(part.Type)), ("value", Text(part.Value)));
        if (part.Unit is not null) item.DefineOwn(new StringValue("unit"), Text(part.Unit));
        if (part.Source is not null) item.DefineOwn(new StringValue("source"), Text(part.Source));
        return (IValue)item;
    }));

    private static StringValue FormatText(IEnumerable<FormatPart> parts) => new(string.Concat(parts.Select(part => part.Value)));

    private static List<FormatPart> ApplyPattern(string pattern, IReadOnlyDictionary<string, IReadOnlyList<FormatPart>> values)
    {
        List<FormatPart> result = [];
        int literal = 0;
        for (int index = 0; index < pattern.Length; index++)
        {
            if (pattern[index] != '{') continue;
            int end = pattern.IndexOf('}', index + 1);
            if (end < 0 || !values.TryGetValue(pattern[(index + 1)..end], out IReadOnlyList<FormatPart>? parts)) continue;
            if (index > literal) result.Add(new FormatPart("literal", pattern[literal..index]));
            result.AddRange(parts);
            index = end;
            literal = end + 1;
        }
        if (literal < pattern.Length) result.Add(new FormatPart("literal", pattern[literal..]));
        return result;
    }

    private static IReadOnlyList<FormatPart> Insert(string pattern, IReadOnlyList<FormatPart> first, IReadOnlyList<FormatPart>? second = null) =>
        ApplyPattern(pattern, new Dictionary<string, IReadOnlyList<FormatPart>>(StringComparer.Ordinal)
        {
            ["0"] = first, ["1"] = second ?? [],
        });

    private static string NumberingSystem(NegotiatedLocale locale, string? specified)
    {
        if (specified is not null && !IntlLocaleId.IsType(specified)) throw RangeError("Invalid numbering system");
        string defaultSystem = IntlFormats.Read(locale.Base, "numberingSystem") ?? "latn";
        return locale.Resolve("nu", specified, defaultSystem, Data.NumberingSystems.ContainsKey);
    }

    private sealed record NumberSymbols(string Decimal, string Group, string Plus, string Minus, string Percent, string Infinity,
        string NaN, string Exponent, string[] Digits, int PrimaryGroup, int SecondaryGroup, int MinimumGroupDigits)
    {
        internal string Localize(string ascii)
        {
            if (Digits[0] == "0") return ascii;
            StringBuilder localized = new(ascii.Length);
            foreach (char character in ascii)
            {
                if (char.IsAsciiDigit(character)) localized.Append(Digits[character - '0']);
                else localized.Append(character);
            }
            return localized.ToString();
        }
    }

    private static NumberSymbols Symbols(string locale, string system)
    {
        string Symbol(string key, string fallback) => IntlFormats.Read(locale, $"number/symbol/{system}/{key}") ??
            IntlFormats.Read(locale, $"number/symbol/latn/{key}") ?? fallback;
        string[] digits = Data.NumberingSystems.GetValueOrDefault(system, "0123456789").EnumerateRunes()
            .Select(code => code.ToString()).ToArray();
        string pattern = IntlFormats.Read(locale, $"number/pattern/{system}/decimal/standard/standard/standard/other") ??
            IntlFormats.Read(locale, "number/pattern/latn/decimal/standard/standard/standard/other") ?? "#,##0.###";
        string whole = pattern.Split('.', ';')[0];
        string[] groups = whole.Split(',');
        int primary = groups.Length >= 2 ? groups[^1].Length : 3;
        int secondary = groups.Length >= 3 ? groups[^2].Length : primary;
        string? minGrouping = IntlFormats.Read(locale, "number/minimumGroupingDigits");
        return new NumberSymbols(Symbol("decimal", "."), Symbol("group", ","), Symbol("plusSign", "+"), Symbol("minusSign", "-"),
            Symbol("percentSign", "%"), Symbol("infinity", "∞"), Symbol("nan", "NaN"), Symbol("exponential", "E"),
            digits, primary, secondary, int.TryParse(minGrouping, CultureInfo.InvariantCulture, out int min) ? min : 1);
    }

    private static List<FormatPart> NumberParts(IntlMathematicalValue rounded, NumberSymbols symbols, int minimumInteger,
        bool grouping, int minimumGroupDigits = 1)
    {
        if (!rounded.IsFinite) return rounded.Kind == IntlMathematicalValue.ValueKind.NaN
            ? [new FormatPart("nan", symbols.NaN)] : [new FormatPart("infinity", symbols.Infinity)];
        var (whole, fraction, visible) = rounded.Parts();
        string integer = whole.ToString(CultureInfo.InvariantCulture).PadLeft(minimumInteger, '0');
        List<FormatPart> parts = [];
        if (grouping && integer.Length >= symbols.PrimaryGroup + minimumGroupDigits)
        {
            int firstGroup = (integer.Length - symbols.PrimaryGroup) % symbols.SecondaryGroup;
            if (firstGroup == 0) firstGroup = symbols.SecondaryGroup;
            int position = 0;
            while (position < integer.Length)
            {
                int width = position == 0 ? firstGroup :
                    integer.Length - position == symbols.PrimaryGroup ? symbols.PrimaryGroup : symbols.SecondaryGroup;
                if (position != 0) parts.Add(new FormatPart("group", symbols.Group));
                parts.Add(new FormatPart("integer", symbols.Localize(integer.Substring(position, width))));
                position += width;
            }
        }
        else parts.Add(new FormatPart("integer", symbols.Localize(integer)));
        if (visible > 0)
        {
            parts.Add(new FormatPart("decimal", symbols.Decimal));
            parts.Add(new FormatPart("fraction", symbols.Localize(fraction.ToString(CultureInfo.InvariantCulture).PadLeft(visible, '0'))));
        }
        return parts;
    }
}

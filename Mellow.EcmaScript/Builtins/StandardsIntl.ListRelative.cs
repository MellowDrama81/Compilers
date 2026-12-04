using System.Globalization;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private void AddListFormat()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("ListFormat", 0, prototype, (args, actualPrototype) =>
        {
            IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(Arguments.Get(args, 0));
            IValue options = Options(Arguments.Get(args, 1), coerce: false);
            TextOption(options, "localeMatcher", "lookup", "best fit");
            string type = TextOption(options, "type", "conjunction", "disjunction", "unit") ?? "conjunction";
            string style = TextOption(options, "style", "long", "short", "narrow") ?? "long";
            return new ListFormatValue(actualPrototype, new NegotiatedLocale(requested).Name, type, style);
        });
        Method(prototype, "format", 1, (receiver, args) =>
            FormatText(ListParts(RequireListFormat(receiver), Arguments.Get(args, 0))));
        Method(prototype, "formatToParts", 1, (receiver, args) =>
            AsParts(ListParts(RequireListFormat(receiver), Arguments.Get(args, 0))));
        Method(prototype, "resolvedOptions", 0, (receiver, _) =>
        {
            ListFormatValue value = RequireListFormat(receiver);
            return Record(("locale", Text(value.Locale)), ("type", Text(value.Type)), ("style", Text(value.Style)));
        });
    }

    private static ListFormatValue RequireListFormat(IValue receiver) => receiver as ListFormatValue
        ?? throw IntlLocaleId.TypeError("Intl.ListFormat method called with an incompatible receiver");

    private static IReadOnlyList<FormatPart> ListParts(ListFormatValue format, IValue input)
    {
        List<FormatPart> result = [];
        if (input is UndefinedValue) return result;
        IteratorRecord iterator = IteratorRecord.Open(input);
        List<string> strings = [];
        while (iterator.TryStep(out IValue item))
        {
            if (item is not (StringValue or CharacterValue))
            {
                iterator.CloseAfterThrow();
                throw IntlLocaleId.TypeError("Intl.ListFormat requires an iterable of strings");
            }
            strings.Add(item.AsString());
        }
        if (strings.Count == 0) return result;

        result.Add(new FormatPart("element", strings[^1]));
        string family = format.Type switch { "conjunction" => "standard", "disjunction" => "or", _ => "unit" };
        if (format.Style != "long") family += "-" + format.Style;
        string language = format.Locale.Split('-')[0];
        for (int index = strings.Count - 2; index >= 0; index--)
        {
            string slot = strings.Count == 2 ? "2" : index == 0 ? "start" : index == strings.Count - 2 ? "end" : "middle";
            string pattern = IntlFormats.Read(format.Locale, $"list/{family}/{slot}", includeRoot: false) ??
                (language == "es" && format.Type == "unit" && format.Style != "narrow"
                    ? IntlFormats.Read(format.Locale, $"list/standard/{slot}", includeRoot: false) : null) ??
                IntlFormats.Read(format.Locale, $"list/{family}/{slot}") ??
                IntlFormats.Read(format.Locale, $"list/{family.Split('-')[0]}/{slot}") ?? "{0}, {1}";
            if (slot is "2" or "end") pattern = ContextualConjunction(language, format.Type, pattern, strings[index + 1]);
            result = Insert(pattern, [new FormatPart("element", strings[index])], result).ToList();
        }
        return result;
    }

    private static string ContextualConjunction(string language, string type, string pattern, string next)
    {
        if (language == "es")
        {
            if (type == "conjunction" && (next.StartsWith("i", StringComparison.OrdinalIgnoreCase) ||
                next.StartsWith("hi", StringComparison.OrdinalIgnoreCase) &&
                !next.StartsWith("hie", StringComparison.OrdinalIgnoreCase) && !next.StartsWith("hia", StringComparison.OrdinalIgnoreCase)))
                return pattern.Replace(" y ", " e ", StringComparison.Ordinal);
            if (type == "disjunction" && (next.StartsWith("o", StringComparison.OrdinalIgnoreCase) ||
                next.StartsWith("ho", StringComparison.OrdinalIgnoreCase) || next.StartsWith('8') || next == "11"))
                return pattern.Replace(" o ", " u ", StringComparison.Ordinal);
        }
        if (language == "he" && type == "conjunction" && next.Length != 0 && next[0] is not (>= '\u0590' and <= '\u05FF'))
            return pattern.Replace("ו{1}", "ו-{1}", StringComparison.Ordinal);
        return pattern;
    }

    private sealed class ListFormatValue(IValue prototype, string locale, string type, string style) : ObjectValue(prototype)
    {
        internal string Locale { get; } = locale;
        internal string Type { get; } = type;
        internal string Style { get; } = style;
    }

    private void AddRelativeTimeFormat()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("RelativeTimeFormat", 0, prototype, (args, actualPrototype) =>
        {
            IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(Arguments.Get(args, 0));
            IValue options = Options(Arguments.Get(args, 1), coerce: true);
            TextOption(options, "localeMatcher", "lookup", "best fit");
            NegotiatedLocale locale = new(requested);
            string system = NumberingSystem(locale, TextOption(options, "numberingSystem"));
            string style = TextOption(options, "style", "long", "short", "narrow") ?? "long";
            string numeric = TextOption(options, "numeric", "always", "auto") ?? "always";
            return new RelativeTimeValue(actualPrototype, locale.Name, locale.Base, system, style, numeric);
        });
        Method(prototype, "format", 2, (receiver, args) => FormatText(RelativeParts(RequireRelativeTime(receiver), args)));
        Method(prototype, "formatToParts", 2, (receiver, args) => AsParts(RelativeParts(RequireRelativeTime(receiver), args)));
        Method(prototype, "resolvedOptions", 0, (receiver, _) =>
        {
            RelativeTimeValue value = RequireRelativeTime(receiver);
            return Record(("locale", Text(value.Locale)), ("style", Text(value.Style)), ("numeric", Text(value.Numeric)),
                ("numberingSystem", Text(value.NumberingSystem)));
        });
    }

    private static RelativeTimeValue RequireRelativeTime(IValue receiver) => receiver as RelativeTimeValue ??
        throw IntlLocaleId.TypeError("Intl.RelativeTimeFormat method called with an incompatible receiver");

    private static IReadOnlyList<FormatPart> RelativeParts(RelativeTimeValue format, IReadOnlyList<IValue> args)
    {
        IValue numeric = Operations.ToArithmetic(Arguments.Get(args, 0));
        string unit = Arguments.Get(args, 1).AsString();
        IntlMathematicalValue value = IntlMathematicalValue.From(numeric);
        if (!value.IsFinite) throw RangeError("Relative time requires a finite number");
        if (unit.EndsWith('s')) unit = unit[..^1];
        if (unit is not ("second" or "minute" or "hour" or "day" or "week" or "month" or "quarter" or "year"))
            throw RangeError("Invalid relative time unit");
        if (format.Numeric == "auto")
        {
            string exact = Operations.AsString(numeric);
            if (ReadPattern(exact) is string literal)
                return [new FormatPart("literal", literal)];
        }
        string direction = value.Negative ? "past" : "future";
        IntlMathematicalValue rounded = value.Round(3, 1, "halfExpand").TrimTo(0);
        string plural = PluralCategory(format.BaseLocale, ordinal: false, rounded);
        string pattern = ReadPattern($"{direction}/{plural}", $"{direction}/other") ?? "{0}";
        List<FormatPart> digits = NumberParts(rounded, format.Symbols, minimumInteger: 1, grouping: true, format.Symbols.MinimumGroupDigits);
        return Insert(pattern, digits.Select(part => part with { Unit = unit }).ToArray());

        string? ReadPattern(string key, string? fallback = null)
        {
            string[] suffixes = format.Style switch { "narrow" => ["-narrow", "-short", ""], "short" => ["-short", ""], _ => [""] };
            foreach (string suffix in suffixes)
            {
                string prefix = $"relative/{unit}{suffix}/";
                string? found = IntlFormats.Read(format.BaseLocale, prefix + key, includeRoot: false) ??
                    (fallback is null ? null : IntlFormats.Read(format.BaseLocale, prefix + fallback, includeRoot: false));
                if (found is not null) return found;
            }
            return IntlFormats.Read("root", $"relative/{unit}/{key}") ??
                (fallback is null ? null : IntlFormats.Read("root", $"relative/{unit}/{fallback}"));
        }
    }

    private sealed class RelativeTimeValue(IValue prototype, string locale, string baseLocale, string numberingSystem, string style,
        string numeric) : ObjectValue(prototype)
    {
        internal string Locale { get; } = locale;
        internal string BaseLocale { get; } = baseLocale;
        internal string NumberingSystem { get; } = numberingSystem;
        internal string Style { get; } = style;
        internal string Numeric { get; } = numeric;
        internal NumberSymbols Symbols { get; } = StandardsIntl.Symbols(baseLocale, numberingSystem);
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private static readonly string[] pluralOrder = ["zero", "one", "two", "few", "many", "other"];
    private static readonly ConcurrentDictionary<(string Locale, bool Ordinal), PluralRule[]> compiledRules = new();

    private void AddPluralRules()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("PluralRules", 0, prototype, (args, actualPrototype) =>
        {
            IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(Arguments.Get(args, 0));
            IValue options = Options(Arguments.Get(args, 1), coerce: true);
            TextOption(options, "localeMatcher", "lookup", "best fit");
            NegotiatedLocale locale = new(requested);
            string type = TextOption(options, "type", "cardinal", "ordinal") ?? "cardinal";
            string notation = TextOption(options, "notation", "standard", "scientific", "engineering", "compact") ?? "standard";
            string compact = TextOption(options, "compactDisplay", "short", "long") ?? "short";
            return new PluralRulesValue(actualPrototype, locale.Name, type, notation, compact, DigitOptions(options, 0, 3, notation));
        });
        Method(prototype, "select", 1, (receiver, args) =>
        {
            PluralRulesValue rules = RequireRules(receiver);
            IntlMathematicalValue value = IntlMathematicalValue.From(Arguments.Get(args, 0));
            return new StringValue(rules.Select(value));
        });
        Method(prototype, "selectRange", 2, (receiver, args) =>
        {
            PluralRulesValue rules = RequireRules(receiver);
            if (Arguments.IsMissing(args, 0) || Arguments.IsMissing(args, 1))
                throw IntlLocaleId.TypeError("Intl.PluralRules.selectRange requires start and end values");
            IntlMathematicalValue start = IntlMathematicalValue.From(args[0]);
            IntlMathematicalValue end = IntlMathematicalValue.From(args[1]);
            if (start.Kind == IntlMathematicalValue.ValueKind.NaN || end.Kind == IntlMathematicalValue.ValueKind.NaN)
                throw RangeError("A plural range cannot contain NaN");
            string first = rules.Select(start);
            string last = rules.Select(end);
            if (rules.SameFormattedValue(start, end)) return new StringValue(first);
            Dictionary<string, string>? table = FindLocaleData(Data.PluralRanges, rules.Locale);
            return new StringValue(table?.GetValueOrDefault("pluralRange-start-" + first + "-end-" + last) ?? "other");
        });
        Method(prototype, "resolvedOptions", 0, (receiver, _) =>
        {
            PluralRulesValue rules = RequireRules(receiver);
            List<(string, IValue)> properties = [("locale", Text(rules.Locale)), ("type", Text(rules.Type)),
                ("notation", Text(rules.Notation))];
            if (rules.Notation == "compact") properties.Add(("compactDisplay", Text(rules.CompactDisplay)));
            properties.AddRange(rules.Digits.PrecisionProperties());
            properties.Add(("pluralCategories", TextList(rules.Categories)));
            properties.AddRange(rules.Digits.RoundingProperties());
            return Record(properties.ToArray());
        });
    }

    private static PluralRulesValue RequireRules(IValue receiver) => receiver as PluralRulesValue ??
        throw IntlLocaleId.TypeError("Intl.PluralRules method called with an incompatible receiver");

    private static TValue? FindLocaleData<TValue>(IReadOnlyDictionary<string, TValue> source, string locale)
    {
        while (true)
        {
            if (source.TryGetValue(locale, out TValue? found)) return found;
            int last = locale.LastIndexOf('-');
            if (last < 0) return default;
            locale = locale[..last];
        }
    }

    private static string PluralCategory(string locale, bool ordinal, IntlMathematicalValue rounded, int exponent = 0)
    {
        if (!rounded.IsFinite) return "other";
        Operands operands = new(rounded, exponent);
        foreach (PluralRule rule in Rules(locale, ordinal))
        {
            if (rule.Alternatives.Any(alternative => alternative.All(relation => relation.Evaluate(operands))))
                return rule.Category;
        }
        return "other";
    }

    private static PluralRule[] Rules(string locale, bool ordinal) => compiledRules.GetOrAdd((locale, ordinal), key =>
    {
        Dictionary<string, string>? rules = FindLocaleData(key.Ordinal ? Data.Ordinals : Data.Cardinals, key.Locale);
        if (rules is null) return [];
        return pluralOrder.Where(category => category != "other" && rules.ContainsKey("pluralRule-count-" + category))
            .Select(category => new PluralRule(category, rules["pluralRule-count-" + category].Split('@', 2)[0]
                .Split(" or ", StringSplitOptions.TrimEntries).Select(alternative => alternative
                    .Split(" and ", StringSplitOptions.TrimEntries).Select(ParseRelation).ToArray()).ToArray())).ToArray();
    });

    private sealed record PluralRule(string Category, Relation[][] Alternatives);

    private static Relation ParseRelation(string text)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        char operand = words[0][0];
        int index = 1;
        int modulus = 0;
        if (words[index] == "%")
        {
            modulus = int.Parse(words[index + 1], CultureInfo.InvariantCulture);
            index += 2;
        }
        bool not = words[index++] == "!=";
        (int, int)[] ranges = words[index].Split(',').Select(range =>
        {
            string[] limits = range.Split("..", StringSplitOptions.None);
            int low = int.Parse(limits[0], CultureInfo.InvariantCulture);
            int high = limits.Length == 1 ? low : int.Parse(limits[1], CultureInfo.InvariantCulture);
            return (low, high);
        }).ToArray();
        return new Relation(operand, modulus, not, ranges);
    }

    private sealed record Relation(char Operand, int Modulus, bool Negate, (int Low, int High)[] Ranges)
    {
        internal bool Evaluate(Operands operands)
        {
            (BigInteger number, bool whole) = operands.Read(Operand);
            if (!whole) return Negate;
            if (Modulus != 0) number %= Modulus;
            return Ranges.Any(range => number >= range.Low && number <= range.High) != Negate;
        }
    }

    private readonly struct Operands
    {
        private readonly BigInteger whole;
        private readonly BigInteger fraction;
        private readonly int visible;
        private readonly BigInteger significantFraction;
        private readonly int visibleSignificant;
        private readonly int exponent;

        internal Operands(IntlMathematicalValue value, int exponent)
        {
            (whole, fraction, visible) = (value with { Scale = value.Scale - exponent }).Parts();
            significantFraction = fraction;
            visibleSignificant = visible;
            if (significantFraction.IsZero) visibleSignificant = 0;
            else
            {
                while ((significantFraction % 10).IsZero)
                {
                    significantFraction /= 10;
                    visibleSignificant--;
                }
            }
            this.exponent = exponent;
        }

        internal (BigInteger Number, bool Whole) Read(char operand) => operand switch
        {
            'n' => (whole, fraction.IsZero),
            'i' => (whole, true),
            'f' => (fraction, true),
            'v' => (visible, true),
            't' => (significantFraction, true),
            'w' => (visibleSignificant, true),
            'c' or 'e' => (exponent, true),
            _ => throw new InvalidOperationException($"Unsupported CLDR plural operand '{operand}'"),
        };
    }

    private sealed class PluralRulesValue(IValue prototype, string locale, string type, string notation, string compactDisplay,
        Digits digits) : ObjectValue(prototype)
    {
        internal string Locale { get; } = locale;
        internal string Type { get; } = type;
        internal string Notation { get; } = notation;
        internal string CompactDisplay { get; } = compactDisplay;
        internal Digits Digits { get; } = digits;
        internal IEnumerable<string> Categories => Rules(Locale, Type == "ordinal").Select(rule => rule.Category).Append("other");

        internal string Select(IntlMathematicalValue value)
        {
            (IntlMathematicalValue rounded, int exponent) = ScaleNotation(value, Notation, Digits, Locale.Split('-')[0]);
            return PluralCategory(Locale, Type == "ordinal", rounded, exponent);
        }

        internal bool SameFormattedValue(IntlMathematicalValue first, IntlMathematicalValue last)
        {
            if (!first.IsFinite || !last.IsFinite) return first == last;
            // FormatNumericToString compares the unsigned formatted digits, including visible fraction digits.
            return Digits.Round(first).Parts() == Digits.Round(last).Parts();
        }
    }
}

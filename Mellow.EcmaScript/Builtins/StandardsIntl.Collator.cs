using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private void AddCollator()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("Collator", 0, prototype, (args, actualPrototype) => new CollatorValue(actualPrototype,
            ReadCollator(Arguments.Get(args, 0), Arguments.Get(args, 1))), callable: true);
        Getter(prototype, "compare", receiver =>
        {
            if (receiver is not CollatorValue collator) throw IntlLocaleId.TypeError("Intl.Collator.compare requires a Collator");
            return collator.Compare ??= new NativeFunction("", (_, args) =>
            {
                string left = Arguments.Get(args, 0).AsString();
                string right = Arguments.Get(args, 1).AsString();
                return new IntegerValue(Compare(left, right, collator.Settings));
            }) { Arity = 2 }.InRealm(realm);
        });
        Method(prototype, "resolvedOptions", 0, (receiver, _) =>
        {
            if (receiver is not CollatorValue collator) throw IntlLocaleId.TypeError("Intl.Collator.resolvedOptions requires a Collator");
            Collation settings = collator.Settings;
            return Record(("locale", Text(settings.Locale)), ("usage", Text(settings.Usage)), ("sensitivity", Text(settings.Sensitivity)),
                ("ignorePunctuation", BooleanValue.From(settings.IgnorePunctuation)), ("collation", Text(settings.Kind)),
                ("numeric", BooleanValue.From(settings.Numeric)), ("caseFirst", Text(settings.CaseFirst)));
        });
    }

    internal static IValue CompareStrings(string left, string right, IValue locales, IValue options) =>
        new IntegerValue(Compare(left, right, ReadCollator(locales, options)));

    private static Collation ReadCollator(IValue locales, IValue rawOptions)
    {
        IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(locales);
        IValue options = Options(rawOptions, coerce: true);
        string usage = TextOption(options, "usage", "sort", "search") ?? "sort";
        TextOption(options, "localeMatcher", "lookup", "best fit");
        string? collation = TextOption(options, "collation");
        if (collation is not null && !IntlLocaleId.IsType(collation))
            throw RangeError("Invalid collation");
        IValue numeric = IntlLocaleId.Read(options, "numeric");
        string? caseFirst = TextOption(options, "caseFirst", "upper", "lower", "false");
        NegotiatedLocale locale = new(requested);
        string language = locale.Culture.TwoLetterISOLanguageName;
        string kind = locale.Resolve("co", collation, "default",
            value => usage == "sort" && AvailableCollations(language).Contains(value, StringComparer.Ordinal));
        string digitMode = locale.Resolve("kn", numeric is UndefinedValue ? null : numeric.AsBool() ? "true" : "false",
            "false", value => value is "true" or "false");
        string caseMode = locale.Resolve("kf", caseFirst, "false", value => value is "upper" or "lower" or "false");
        string sensitivity = TextOption(options, "sensitivity", "base", "accent", "case", "variant")
            ?? (usage == "search" ? "base" : "variant");
        IValue punctuation = IntlLocaleId.Read(options, "ignorePunctuation");
        bool ignorePunctuation = punctuation is UndefinedValue ? language == "th" : punctuation.AsBool();
        CompareInfo compare = locale.Culture.CompareInfo;
        if (kind != "default")
        {
            try { compare = CultureInfo.GetCultureInfo(locale.Base + "-u-co-" + kind).CompareInfo; }
            catch (CultureNotFoundException) { }
        }
        return new Collation(locale.Name, compare, usage, kind, sensitivity, ignorePunctuation, digitMode == "true", caseMode);
    }

    private static IEnumerable<string> AvailableCollations(string language)
    {
        return language switch
        {
            "de" => ["emoji", "eor", "phonebk"],
            "es" => ["emoji", "eor", "trad"],
            "sv" or "fi" => ["emoji", "eor", "trad"],
            "zh" => ["emoji", "eor", "big5han", "gb2312", "pinyin", "stroke", "unihan", "zhuyin"],
            "ja" or "ko" => ["emoji", "eor", "unihan"],
            "da" => ["emoji", "eor", "trad"],
            _ => ["emoji", "eor"],
        };
    }

    private static int Compare(string left, string right, Collation settings)
    {
        left = UnicodeText.Normalize(left);
        right = UnicodeText.Normalize(right);
        if (settings.Usage == "search" && settings.Sensitivity == "base" &&
            settings.CompareInfo.Name.Split('-')[0] == "de")
        {
            left = ExpandGermanUmlauts(left);
            right = ExpandGermanUmlauts(right);
        }
        CompareOptions options = settings.Sensitivity switch
        {
            "base" => CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace,
            "accent" => CompareOptions.IgnoreCase,
            "case" => CompareOptions.IgnoreNonSpace,
            _ => CompareOptions.None,
        };
        if (settings.IgnorePunctuation)
        {
            left = WithoutPunctuation(left);
            right = WithoutPunctuation(right);
        }
        else if ((left.Length == 0) != (right.Length == 0) && WithoutPunctuation(left + right).Length == 0)
        {
            return left.Length == 0 ? -1 : 1;
        }
        if (settings.Numeric)
        {
            left = CollationDigits(left);
            right = CollationDigits(right);
        }
        if (settings.CaseFirst != "false" && settings.Sensitivity is "case" or "variant" &&
            settings.CompareInfo.Compare(left, right, options | CompareOptions.IgnoreCase) == 0)
        {
            for (int index = 0; index < Math.Min(left.Length, right.Length); index++)
            {
                char a = left[index];
                char b = right[index];
                if (a != b && char.ToUpperInvariant(a) == char.ToUpperInvariant(b) && char.IsUpper(a) != char.IsUpper(b))
                    return char.IsUpper(a) == (settings.CaseFirst == "upper") ? -1 : 1;
            }
        }
        return Math.Sign(settings.CompareInfo.Compare(left, right, options));
    }

    private static string ExpandGermanUmlauts(string value) => value.Replace("ä", "ae", StringComparison.Ordinal)
        .Replace("ö", "oe", StringComparison.Ordinal).Replace("ü", "ue", StringComparison.Ordinal)
        .Replace("Ä", "AE", StringComparison.Ordinal).Replace("Ö", "OE", StringComparison.Ordinal).Replace("Ü", "UE", StringComparison.Ordinal);

    private static string WithoutPunctuation(string value)
    {
        StringBuilder result = new(value.Length);
        for (int index = 0; index < value.Length;)
        {
            int length = char.IsSurrogatePair(value, index) ? 2 : 1;
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(value, index);
            if (!char.IsWhiteSpace(value[index]) && category is not (UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or
                UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation or
                UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation)) result.Append(value, index, length);
            index += length;
        }
        return result.ToString();
    }

    private static string CollationDigits(string value)
    {
        StringBuilder? result = null;
        int copied = 0;
        for (int index = 0; index < value.Length;)
        {
            if (CharUnicodeInfo.GetDecimalDigitValue(value, index) < 0)
            {
                index += Width(index);
                continue;
            }

            result ??= new StringBuilder(value.Length);
            result.Append(value, copied, index - copied);
            while (index < value.Length && CharUnicodeInfo.GetDecimalDigitValue(value, index) == 0)
                index += Width(index);
            int significant = index;
            int digits = 0;
            while (index < value.Length && CharUnicodeInfo.GetDecimalDigitValue(value, index) >= 0)
            {
                index += Width(index);
                digits++;
            }

            // A length prefix lets the platform compare numeric magnitude at
            // the same collation level as letters, before case or accents.
            string length = Math.Max(1, digits).ToString(CultureInfo.InvariantCulture);
            result.Append('1', length.Length).Append('0').Append(length);
            if (digits == 0) result.Append('0');
            for (int position = significant; position < index; position += Width(position))
                result.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(value, position)));
            copied = index;
        }
        return result?.Append(value, copied, value.Length - copied).ToString() ?? value;

        int Width(int index) => char.IsSurrogatePair(value, index) ? 2 : 1;
    }

    private sealed record Collation(string Locale, CompareInfo CompareInfo, string Usage, string Kind, string Sensitivity,
        bool IgnorePunctuation, bool Numeric, string CaseFirst);

    private sealed class CollatorValue(IValue prototype, Collation settings) : ObjectValue(prototype)
    {
        internal Collation Settings { get; } = settings;
        internal NativeFunction? Compare { get; set; }
    }
}

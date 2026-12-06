using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private void AddDisplayNames()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("DisplayNames", 2, prototype, (args, actualPrototype) =>
        {
            IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(Arguments.Get(args, 0));
            if (Arguments.IsMissing(args, 1)) throw IntlLocaleId.TypeError("Intl.DisplayNames requires an options object");
            IValue options = Options(args[1], coerce: false);
            TextOption(options, "localeMatcher", "lookup", "best fit");
            NegotiatedLocale locale = new(requested);
            string style = TextOption(options, "style", "narrow", "short", "long") ?? "long";
            string type = TextOption(options, "type", "language", "region", "script", "currency", "calendar", "dateTimeField")
                ?? throw IntlLocaleId.TypeError("Intl.DisplayNames requires a type");
            string fallback = TextOption(options, "fallback", "code", "none") ?? "code";
            string display = TextOption(options, "languageDisplay", "dialect", "standard") ?? "dialect";
            return new DisplayNamesValue(actualPrototype, locale.Name, style, type, fallback, display);
        });
        Method(prototype, "of", 1, (receiver, args) => DisplayName(RequireDisplayNames(receiver), Arguments.Get(args, 0)));
        Method(prototype, "resolvedOptions", 0, (receiver, _) =>
        {
            DisplayNamesValue value = RequireDisplayNames(receiver);
            ObjectValue result = Record(("locale", Text(value.Locale)), ("style", Text(value.Style)), ("type", Text(value.Type)),
                ("fallback", Text(value.Fallback)));
            if (value.Type == "language") result.DefineOwn(new StringValue("languageDisplay"), Text(value.LanguageDisplay));
            return result;
        });
    }

    private static DisplayNamesValue RequireDisplayNames(IValue receiver) => receiver as DisplayNamesValue ??
        throw IntlLocaleId.TypeError("Intl.DisplayNames method called with an incompatible receiver");

    private static IValue DisplayName(DisplayNamesValue format, IValue requested)
    {
        string code = requested.AsString();
        string? name;
        switch (format.Type)
        {
            case "language":
                IntlLocaleId language = IntlLocaleId.Parse(code);
                if (language.Extensions.Count != 0) throw IntlLocaleId.InvalidLocale(code);
                code = language.BaseName;
                name = LanguageName(format, language);
                break;
            case "script":
                if (!IntlLocaleId.IsScript(code)) throw RangeError("Invalid script code");
                code = IntlLocaleId.Parse("und-" + code).Script!;
                name = Display(format.Locale, "script//" + code, format.Style);
                break;
            case "region":
                if (!IntlLocaleId.IsRegion(code)) throw RangeError("Invalid region code");
                code = IntlLocaleId.Parse("und-" + code).Region!;
                name = Display(format.Locale, "territory//" + code, format.Style);
                break;
            case "currency":
                if (code.Length != 3 || !code.All(char.IsAsciiLetter)) throw RangeError("Invalid currency code");
                code = code.ToUpperInvariant();
                name = IntlFormats.Read(format.Locale, $"currency/{code}/displayName/standard");
                break;
            case "calendar":
                if (!IntlLocaleId.IsType(code)) throw RangeError("Invalid calendar code");
                code = IntlLocaleId.CanonicalType("ca", code.ToLowerInvariant());
                name = Display(format.Locale, "type/calendar/" + (code == "gregory" ? "gregorian" : code), format.Style);
                break;
            default:
                string field = code switch
                {
                    "weekOfYear" => "week", "dayPeriod" => "dayperiod", "timeZoneName" => "zone",
                    "era" or "year" or "quarter" or "month" or "weekday" or "day" or "hour" or "minute" or "second" => code,
                    _ => throw RangeError("Invalid date-time field"),
                };
                string suffix = format.Style == "long" ? "" : "-" + format.Style;
                name = IntlFormats.Read(format.Locale, "display/dateTimeField/" + field + suffix) ??
                    IntlFormats.Read(format.Locale, "display/dateTimeField/" + field);
                break;
        }
        return Text(name ?? (format.Fallback == "code" ? code : null));
    }

    private static string? LanguageName(DisplayNamesValue format, IntlLocaleId locale)
    {
        string? name = null;
        string? script = locale.Script;
        string? region = locale.Region;
        List<string> details = [];
        if (format.LanguageDisplay == "dialect" && (script is not null || region is not null))
        {
            if (script is not null && region is not null)
                name = Language(locale.Language + "_" + script + "_" + region);
            if (name is not null) script = region = null;
            else if (script is not null && Language(locale.Language + "_" + script) is string scripted)
            {
                name = scripted;
                script = null;
            }
            else if (region is not null && Language(locale.Language + "_" + region) is string regional)
            {
                name = regional;
                region = null;
            }
        }
        name ??= Language(locale.Language);
        if (name is null) return null;
        if (script is not null) details.Add(Display(format.Locale, "script//" + script, format.Style) ?? script);
        if (region is not null) details.Add(Display(format.Locale, "territory//" + region, format.Style) ?? region);
        foreach (string variant in locale.Variants)
            details.Add(Display(format.Locale, "variant//" + variant.ToUpperInvariant(), format.Style) ?? variant);
        if (details.Count == 0) return name;
        string separator = IntlFormats.Read(format.Locale, "display/pattern/localeSeparator") ?? "{0}, {1}";
        string detail = details.Aggregate((left, right) => separator.Replace("{0}", left, StringComparison.Ordinal)
            .Replace("{1}", right, StringComparison.Ordinal));
        string pattern = IntlFormats.Read(format.Locale, "display/pattern/localePattern") ?? "{0} ({1})";
        return pattern.Replace("{0}", name, StringComparison.Ordinal).Replace("{1}", detail, StringComparison.Ordinal);

        string? Language(string tag) => Display(format.Locale, "language//" + tag, format.Style);
    }

    private static string? Display(string locale, string key, string width)
    {
        string prefix = "display/" + key + "/";
        return (width == "long" ? null : IntlFormats.Read(locale, prefix + width)) ??
            (width == "narrow" ? IntlFormats.Read(locale, prefix + "short") : null) ?? IntlFormats.Read(locale, prefix + "long");
    }

    private sealed class DisplayNamesValue(IValue prototype, string locale, string style, string type, string fallback,
        string languageDisplay) : ObjectValue(prototype)
    {
        internal string Locale { get; } = locale;
        internal string Style { get; } = style;
        internal string Type { get; } = type;
        internal string Fallback { get; } = fallback;
        internal string LanguageDisplay { get; } = languageDisplay;
    }
}

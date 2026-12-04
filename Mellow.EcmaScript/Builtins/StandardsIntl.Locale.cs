using System.Globalization;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed class IntlLocaleValue(IntlLocaleId locale, IValue prototype) : ObjectValue(prototype)
{
    internal IntlLocaleId Locale { get; } = locale;
}

internal sealed partial class StandardsIntl
{
    private static readonly string[] weekdays = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    private void AddLocale()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        NativeFunction constructor = new ServiceConstructor("Locale", 1, realm, prototype, ConstructLocale, callable: false);
        realm.IntlPrototypes.Add("Locale", prototype);
        AddConstructor(constructor);
        prototype.DefineOwn(new StringValue("constructor"), constructor, enumerable: false);
        prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("Intl.Locale"), false, false, true);
        Getter(prototype, "baseName", receiver => Text(LocaleOf(receiver).BaseName));
        Getter(prototype, "language", receiver => Text(LocaleOf(receiver).Language));
        Getter(prototype, "script", receiver => Text(LocaleOf(receiver).Script));
        Getter(prototype, "region", receiver => Text(LocaleOf(receiver).Region));
        Getter(prototype, "variants", receiver =>
        {
            string[] variants = LocaleOf(receiver).Variants;
            return variants.Length == 0 ? UndefinedValue.Instance : Text(string.Join('-', variants));
        });
        foreach ((string property, string key) in new[]
        {
            ("calendar", "ca"), ("caseFirst", "kf"), ("collation", "co"), ("firstDayOfWeek", "fw"),
            ("hourCycle", "hc"), ("numberingSystem", "nu"),
        })
            Getter(prototype, property, receiver =>
            {
                string? value = LocaleOf(receiver).UnicodeValue(key);
                return Text(value == "true" ? "" : value);
            });
        Getter(prototype, "numeric", receiver => BooleanValue.From(LocaleOf(receiver).UnicodeValue("kn") == "true"));
        Method(prototype, "toString", 0, (receiver, _) => Text(LocaleOf(receiver).ToString()));
        Method(prototype, "maximize", 0, (receiver, _) => new IntlLocaleValue(IntlLocaleId.Maximize(LocaleOf(receiver)), prototype));
        Method(prototype, "minimize", 0, (receiver, _) => new IntlLocaleValue(IntlLocaleId.Minimize(LocaleOf(receiver)), prototype));
        Method(prototype, "getCalendars", 0, (receiver, _) => CalendarOptions(LocaleOf(receiver)));
        Method(prototype, "getCollations", 0, (receiver, _) => CollationOptions(LocaleOf(receiver)));
        Method(prototype, "getHourCycles", 0, (receiver, _) => HourCycleOptions(LocaleOf(receiver)));
        Method(prototype, "getNumberingSystems", 0, (receiver, _) => NumberingSystemOptions(LocaleOf(receiver)));
        Method(prototype, "getTimeZones", 0, (receiver, _) => TimeZones(LocaleOf(receiver)));
        Method(prototype, "getTextInfo", 0, (receiver, _) => TextInfo(LocaleOf(receiver)));
        Method(prototype, "getWeekInfo", 0, (receiver, _) => WeekInfo(LocaleOf(receiver)));
    }

    private static IntlLocaleId LocaleOf(IValue value) => value is IntlLocaleValue locale ? locale.Locale :
        throw IntlLocaleId.TypeError("Intl.Locale method called with an incompatible receiver");

    private static IValue ConstructLocale(IReadOnlyList<IValue> args, IValue prototype)
    {
        IValue tag = Arguments.Get(args, 0);
        if (tag is not (StringValue or CharacterValue) && !PropertyAccess.IsObject(tag))
            throw IntlLocaleId.TypeError("Intl.Locale requires a language tag");
        string text = tag is IntlLocaleValue existing ? existing.Locale.ToString() : tag.AsString();
        IValue options = Options(Arguments.Get(args, 1), coerce: true);
        IntlLocaleId locale = IntlLocaleId.Parse(text);
        string? language = TextOption(options, "language");
        if (language is not null && !IntlLocaleId.IsLanguage(language)) throw IntlLocaleId.InvalidLocale(language);
        string? script = TextOption(options, "script");
        if (script is not null && !IntlLocaleId.IsScript(script)) throw IntlLocaleId.InvalidLocale(script);
        string? region = TextOption(options, "region");
        if (region is not null && !IntlLocaleId.IsRegion(region)) throw IntlLocaleId.InvalidLocale(region);
        string? variants = TextOption(options, "variants");
        string[]? specified = variants?.ToLowerInvariant().Split('-');
        if (specified is not null && (specified.Any(variant => !IntlLocaleId.IsVariant(variant)) ||
            specified.Distinct(StringComparer.Ordinal).Count() != specified.Length))
            throw IntlLocaleId.InvalidLocale(variants!);
        locale = locale with { Language = language ?? locale.Language, Script = script ?? locale.Script,
            Region = region ?? locale.Region, Variants = specified ?? locale.Variants };

        List<KeyValuePair<string, string>> extensions = [];
        AddType("ca", TextOption(options, "calendar"));
        AddType("co", TextOption(options, "collation"));
        string? firstDay = TextOption(options, "firstDayOfWeek");
        if (firstDay is { Length: 1 } && firstDay[0] is >= '0' and <= '7')
            firstDay = weekdays[(firstDay[0] - '0' + 6) % 7];
        AddType("fw", firstDay);
        AddType("hc", TextOption(options, "hourCycle", "h11", "h12", "h23", "h24"));
        AddType("kf", TextOption(options, "caseFirst", "upper", "lower", "false"));
        IValue numeric = IntlLocaleId.Read(options, "numeric");
        if (numeric is not UndefinedValue) extensions.Add(new("kn", numeric.AsBool() ? "true" : "false"));
        AddType("nu", TextOption(options, "numberingSystem"));
        return new IntlLocaleValue(IntlLocaleId.Parse(locale.WithUnicodeOptions(extensions).ToString()), prototype);

        void AddType(string key, string? value)
        {
            if (value is null) return;
            if (!IntlLocaleId.IsType(value)) throw RangeError($"Invalid Unicode locale option '{key}'");
            extensions.Add(new(key, value.ToLowerInvariant()));
        }
    }

    private static ListValue CalendarOptions(IntlLocaleId locale)
    {
        if (locale.UnicodeValue("ca") is string specified) return TextList([specified]);
        CultureInfo culture = LocaleCulture(locale);
        return TextList(culture.OptionalCalendars.Select(CalendarName).Distinct(StringComparer.Ordinal));
    }

    private static string CalendarName(Calendar calendar) => calendar switch
    {
        ThaiBuddhistCalendar => "buddhist",
        HebrewCalendar => "hebrew",
        HijriCalendar => "islamic-civil",
        JapaneseCalendar => "japanese",
        KoreanCalendar => "dangi",
        PersianCalendar => "persian",
        TaiwanCalendar => "roc",
        UmAlQuraCalendar => "islamic-umalqura",
        _ => "gregory",
    };

    private static ListValue CollationOptions(IntlLocaleId locale) =>
        locale.UnicodeValue("co") is string specified ? TextList([specified]) : TextList(AvailableCollations(locale.Language));

    private static ListValue HourCycleOptions(IntlLocaleId locale)
    {
        if (locale.UnicodeValue("hc") is string specified) return TextList([specified]);
        string region = IntlLocaleId.Maximize(locale).Region ?? "001";
        string[] cycles = Data.HourCycles.GetValueOrDefault(region, Data.HourCycles["001"]);
        return TextList(cycles.Select(cycle => cycle[0] switch
        {
            'h' => "h12", 'K' => "h11", 'k' => "h24", _ => "h23",
        }).Distinct(StringComparer.Ordinal));
    }

    private static ListValue NumberingSystemOptions(IntlLocaleId locale)
    {
        if (locale.UnicodeValue("nu") is string specified) return TextList([specified]);
        string digits = string.Concat(LocaleCulture(locale).NumberFormat.NativeDigits);
        string system = Data.NumberingSystems.FirstOrDefault(entry => entry.Value == digits).Key ?? "latn";
        return TextList([system]);
    }

    private static IValue TimeZones(IntlLocaleId locale)
    {
        if (locale.Region is null) return UndefinedValue.Instance;
        return TextList(Data.RegionalTimeZones.GetValueOrDefault(locale.Region, []));
    }

    private static IValue TextInfo(IntlLocaleId locale)
    {
        string? script = IntlLocaleId.Maximize(locale).Script;
        bool rtl = script is "Adlm" or "Arab" or "Hebr" or "Mand" or "Nkoo" or "Rohg" or "Samr" or "Syrc" or "Thaa" or "Yezi";
        return Record(("direction", new StringValue(rtl ? "rtl" : "ltr")));
    }

    private static IValue WeekInfo(IntlLocaleId locale)
    {
        string region = IntlLocaleId.Maximize(locale).Region ?? "001";
        string Lookup(string key) => Data.WeekData[key].GetValueOrDefault(region, Data.WeekData[key]["001"]);
        int first = Array.IndexOf(weekdays, locale.UnicodeValue("fw"));
        if (first < 0) first = Array.IndexOf(weekdays, Lookup("firstDay"));
        int start = Array.IndexOf(weekdays, Lookup("weekendStart"));
        int end = Array.IndexOf(weekdays, Lookup("weekendEnd"));
        List<int> weekend = [];
        for (int offset = 0; offset <= (end - start + 7) % 7; offset++)
            weekend.Add((start + offset) % 7 + 1);
        return Record(("firstDay", new IntegerValue(first + 1)),
            ("weekend", new ListValue(weekend.Order().Select(day => (IValue)new IntegerValue(day)))));
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private static readonly string[] dateFields = ["weekday", "era", "year", "month", "day", "dayPeriod", "hour",
        "minute", "second", "fractionalSecondDigits", "timeZoneName"];
    private static readonly string[] calendars = ["buddhist", "chinese", "dangi", "gregory", "hebrew", "islamic", "islamic-civil",
        "islamic-tbla", "islamic-umalqura", "iso8601", "japanese", "persian", "roc"];
    private static readonly ConcurrentDictionary<(string Locale, string Calendar), (string Key, string Pattern)[]> dateSkeletons = new();
    private static readonly Lazy<Dictionary<string, (string Id, string Primary)>> namedZones = new(() =>
        Data.TimeZones.ToDictionary(zone => zone.Key, zone => (zone.Key, zone.Value), StringComparer.OrdinalIgnoreCase));

    private void AddDateTimeFormat()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        CreateService("DateTimeFormat", 0, prototype, (args, actualPrototype) => new DateTimeFormatValue(actualPrototype,
            ReadDateFormat(Arguments.Get(args, 0), Arguments.Get(args, 1))), callable: true, legacy: true);
        Getter(prototype, "format", receiver =>
        {
            DateTimeFormatValue format = RequireDateTimeFormat(receiver, unwrap: true);
            return format.BoundFormat ??= new NativeFunction("", (_, args) => FormatText(DateParts(format.Options,
                DateArgument(Arguments.Get(args, 0))))) { Arity = 1 }.InRealm(realm);
        });
        Method(prototype, "formatToParts", 1, (receiver, args) => AsParts(DateParts(RequireDateTimeFormat(receiver).Options,
            DateArgument(Arguments.Get(args, 0)))));
        Method(prototype, "formatRange", 2, (receiver, args) => FormatText(DateRange(RequireDateTimeFormat(receiver).Options, args)));
        Method(prototype, "formatRangeToParts", 2, (receiver, args) => AsParts(DateRange(RequireDateTimeFormat(receiver).Options, args)));
        Method(prototype, "resolvedOptions", 0, (receiver, _) => DateResolved(RequireDateTimeFormat(receiver, unwrap: true).Options));
    }

    internal static IValue DateToLocaleString(DateValue date, IValue locales, IValue options, string format)
    {
        if (!date.IsValid) return new StringValue("Invalid Date");
        return FormatText(DateParts(ReadDateFormat(locales, options, format switch
        {
            "d" => DateDefaults.DateOnly, "T" => DateDefaults.Time, _ => DateDefaults.All,
        }), date.Time));
    }

    private static DateTimeFormatValue RequireDateTimeFormat(IValue receiver, bool unwrap = false) => receiver as DateTimeFormatValue ??
        (unwrap ? UnwrapLegacy(receiver, "DateTimeFormat") as DateTimeFormatValue : null) ??
        throw IntlLocaleId.TypeError("Intl.DateTimeFormat method called with an incompatible receiver");

    private static DateSettings ReadDateFormat(IValue locales, IValue rawOptions, DateDefaults defaults = DateDefaults.Date)
    {
        IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(locales);
        IValue options = Options(rawOptions, coerce: true);
        TextOption(options, "localeMatcher", "lookup", "best fit");
        string? requestedCalendar = TextOption(options, "calendar");
        if (requestedCalendar is not null && !IntlLocaleId.IsType(requestedCalendar)) throw RangeError("Invalid calendar");
        if (requestedCalendar is not null) requestedCalendar = IntlLocaleId.CanonicalType("ca", requestedCalendar.ToLowerInvariant());
        string? requestedNumbers = TextOption(options, "numberingSystem");
        if (requestedNumbers is not null && !IntlLocaleId.IsType(requestedNumbers)) throw RangeError("Invalid numbering system");
        IValue hour12 = IntlLocaleId.Read(options, "hour12");
        string? requestedCycle = TextOption(options, "hourCycle", "h11", "h12", "h23", "h24");
        NegotiatedLocale locale = new(requested);
        string calendar = locale.Resolve("ca", requestedCalendar, CalendarName(locale.Culture.DateTimeFormat.Calendar),
            value => calendars.Contains(value, StringComparer.Ordinal));
        string numbers = NumberingSystem(locale, requestedNumbers);
        IntlLocaleId parsedLocale = IntlLocaleId.Parse(locale.Base);
        string[] cycles = HoursFor(parsedLocale);
        string hourCycle = locale.Resolve("hc", requestedCycle, cycles[0],
            value => value is "h11" or "h12" or "h23" or "h24");
        if (hour12 is not UndefinedValue)
        {
            bool twelve = hour12.AsBool();
            hourCycle = cycles.FirstOrDefault(cycle => TwelveHour(cycle) == twelve) ?? (twelve ? "h12" : "h23");
            locale.RemoveExtension("hc");
        }
        ZoneSettings zone = ResolveZone(IntlLocaleId.Read(options, "timeZone"));

        Dictionary<string, string> fields = new(StringComparer.Ordinal);
        Add("weekday", "narrow", "short", "long");
        Add("era", "narrow", "short", "long");
        Add("year", "2-digit", "numeric");
        Add("month", "2-digit", "numeric", "narrow", "short", "long");
        Add("day", "2-digit", "numeric");
        Add("dayPeriod", "narrow", "short", "long");
        Add("hour", "2-digit", "numeric");
        Add("minute", "2-digit", "numeric");
        Add("second", "2-digit", "numeric");
        if (NumberOption(options, "fractionalSecondDigits", 1, 3) is int fraction)
            fields["fractionalSecondDigits"] = fraction.ToString(CultureInfo.InvariantCulture);
        Add("timeZoneName", "short", "long", "shortOffset", "longOffset", "shortGeneric", "longGeneric");
        string matcher = TextOption(options, "formatMatcher", "basic", "best fit") ?? "best fit";
        string? dateStyle = TextOption(options, "dateStyle", "full", "long", "medium", "short");
        string? timeStyle = TextOption(options, "timeStyle", "full", "long", "medium", "short");
        if (dateStyle is not null || timeStyle is not null)
        {
            if (fields.Count != 0) throw IntlLocaleId.TypeError("Date and time styles cannot be combined with individual fields");
            if (defaults == DateDefaults.Time && dateStyle is not null || defaults == DateDefaults.DateOnly && timeStyle is not null)
                throw IntlLocaleId.TypeError("The style does not match the Date method");
        }
        else
        {
            bool hasDate = dateFields.Take(5).Any(field => field != "era" && fields.ContainsKey(field));
            bool hasTime = dateFields.Skip(5).Take(5).Any(fields.ContainsKey);
            if (!(hasDate && defaults != DateDefaults.Time) && !(hasTime && defaults != DateDefaults.DateOnly))
            {
                if (defaults != DateDefaults.Time) fields["year"] = fields["month"] = fields["day"] = "numeric";
                if (defaults is DateDefaults.Time or DateDefaults.All) fields["hour"] = fields["minute"] = fields["second"] = "numeric";
            }
        }

        string pattern = BuildDatePattern(locale.Base, calendar, fields, dateStyle, timeStyle, hourCycle, matcher);
        DateToken[] tokens = TokenizeDatePattern(pattern).ToArray();
        string? resolvedCycle = tokens.Any(token => token.Symbol is 'h' or 'H' or 'K' or 'k') ? hourCycle : null;
        return new DateSettings(locale.Name, locale.Base, calendar, numbers, zone, resolvedCycle, dateStyle, timeStyle,
            fields, tokens, Symbols(locale.Base, numbers));

        void Add(string name, params string[] allowed)
        {
            if (TextOption(options, name, allowed) is string value) fields.Add(name, value);
        }
    }

    private static bool TwelveHour(string cycle) => cycle is "h11" or "h12";

    private static string[] HoursFor(IntlLocaleId locale)
    {
        string region = IntlLocaleId.Maximize(locale).Region ?? "001";
        return Data.HourCycles.GetValueOrDefault(region, Data.HourCycles["001"]).Select(cycle => cycle[0] switch
        {
            'h' => "h12", 'K' => "h11", 'k' => "h24", _ => "h23",
        }).Distinct(StringComparer.Ordinal).ToArray();
    }

    private static double DateArgument(IValue value)
    {
        double time = value is UndefinedValue ? DateValue.Now().Time : Operations.ToArithmetic(value).AsDouble();
        return ClipDateArgument(time);
    }

    private static double ClipDateArgument(double time)
    {
        double clipped = DateValue.TimeClip(time);
        return double.IsNaN(clipped) ? throw RangeError("Invalid time value") : clipped;
    }

    private static IValue DateResolved(DateSettings format)
    {
        List<(string, IValue)> properties = [("locale", Text(format.Locale)), ("calendar", Text(format.Calendar)),
            ("numberingSystem", Text(format.NumberingSystem)), ("timeZone", Text(format.Zone.Name))];
        if (format.HourCycle is string cycle)
        {
            properties.Add(("hourCycle", Text(cycle)));
            properties.Add(("hour12", BooleanValue.From(TwelveHour(cycle))));
        }
        if (format.DateStyle is not null || format.TimeStyle is not null)
        {
            if (format.DateStyle is not null) properties.Add(("dateStyle", Text(format.DateStyle)));
            if (format.TimeStyle is not null) properties.Add(("timeStyle", Text(format.TimeStyle)));
        }
        else
        {
            Dictionary<string, int> actual = format.Pattern.Where(token => token.Field is not null)
                .GroupBy(token => token.Field!).ToDictionary(group => group.Key, group => group.First().Width, StringComparer.Ordinal);
            foreach (string name in dateFields)
            {
                if (!format.Fields.TryGetValue(name, out string? requested) || !actual.TryGetValue(name, out int width)) continue;
                IValue value = name == "fractionalSecondDigits" ? new IntegerValue(width) :
                    name is "year" or "day" or "hour" or "minute" or "second" ? Text(width == 2 ? "2-digit" : "numeric") :
                    // The selected pattern decides whether the month is a number or a name.
                    name == "month" && (width < 3) != (requested is "numeric" or "2-digit") ?
                        Text(width switch { 1 => "numeric", 2 => "2-digit", 3 => "short", 4 => "long", _ => "narrow" }) :
                    Text(requested);
                properties.Add((name, value));
            }
        }
        return Record(properties.ToArray());
    }

    private static ZoneSettings ResolveZone(IValue value)
    {
        if (value is UndefinedValue)
        {
            TimeZoneInfo local = DateValue.LocalTimeZone;
            string original = TimeZoneInfo.TryConvertWindowsIdToIanaId(local.Id, out string? iana) ? iana : local.Id;
            string primary = namedZones.Value.TryGetValue(original, out var entry) ? entry.Primary : "UTC";
            return new ZoneSettings(primary, local, null);
        }
        string text = value.AsString();
        if (text.Length > 0 && text[0] is '+' or '-')
        {
            string digits = text[1..];
            if (digits.Length == 5 && digits[2] == ':') digits = digits.Remove(2, 1);
            if (digits.Length is not (2 or 4) || !digits.All(char.IsAsciiDigit)) throw RangeError("Invalid time zone offset");
            int hour = int.Parse(digits[..2], CultureInfo.InvariantCulture);
            int minute = digits.Length == 2 ? 0 : int.Parse(digits[2..], CultureInfo.InvariantCulture);
            if (hour > 23 || minute > 59) throw RangeError("Invalid time zone offset");
            int total = (hour * 60 + minute) * (text[0] == '-' ? -1 : 1);
            return new ZoneSettings((total < 0 ? "-" : "+") + $"{hour:D2}:{minute:D2}", null, TimeSpan.FromMinutes(total));
        }
        if (!namedZones.Value.TryGetValue(text, out var match)) throw RangeError($"Invalid time zone '{text}'");
        IanaTimeZones rules = IanaTimeZones.Find(match.Primary) ?? IanaTimeZones.Find(match.Id) ??
            throw RangeError($"Time zone '{text}' is unavailable");
        return new ZoneSettings(match.Primary, null, null, rules);
    }

    private static IReadOnlyList<FormatPart> DateRange(DateSettings format, IReadOnlyList<IValue> args)
    {
        if (Arguments.IsMissing(args, 0) || Arguments.IsMissing(args, 1))
            throw IntlLocaleId.TypeError("Intl.DateTimeFormat requires both range endpoints");
        double start = Operations.ToArithmetic(args[0]).AsDouble();
        double end = Operations.ToArithmetic(args[1]).AsDouble();
        start = ClipDateArgument(start);
        end = ClipDateArgument(end);
        IReadOnlyList<FormatPart> first = DateParts(format, start);
        IReadOnlyList<FormatPart> last = DateParts(format, end);
        if (first.SequenceEqual(last)) return first.Select(part => part with { Source = "shared" }).ToArray();
        if (FormatInterval(format, start, end, first, last) is { } interval) return interval;
        string separator = IntlFormats.Read(format.BaseLocale, "date/interval/" + format.Calendar) ??
            IntlFormats.Read(format.BaseLocale, "date/interval/gregorian") ?? "{0} – {1}";
        return Insert(separator, first.Select(part => part with { Source = "startRange" }).ToArray(),
            last.Select(part => part with { Source = "endRange" }).ToArray())
            .Select(part => part.Source is null ? part with { Source = "shared" } : part).ToArray();
    }

    private static IReadOnlyList<FormatPart>? FormatInterval(DateSettings format, double start, double end,
        IReadOnlyList<FormatPart> first, IReadOnlyList<FormatPart> last)
    {
        string[] fields = ["era", "year", "month", "weekday", "day", "dayPeriod", "hour", "minute", "second", "fractionalSecondDigits", "timeZoneName"];
        string skeleton = "";
        char largestDifference = '\0';
        foreach (string field in fields)
        {
            DateToken? token = format.Pattern.FirstOrDefault(token => token.Field == field);
            if (token is null) continue;
            bool explicitField = format.Fields.TryGetValue(field, out string? width);
            if (field != "dayPeriod" || explicitField || token.Symbol != 'a')
                skeleton += explicitField ? FieldPattern(field, width!, format.HourCycle ?? "h23") : token.Text;
            string partType = field == "fractionalSecondDigits" ? "fractionalSecond" : field;
            if (field == "year" && !first.Any(part => part.Type == partType)) partType = "relatedYear";
            if (largestDifference == '\0' && first.FirstOrDefault(part => part.Type == partType)?.Value !=
                last.FirstOrDefault(part => part.Type == partType)?.Value)
                largestDifference = field switch { "month" => 'M', "year" => 'y', _ => token.Symbol!.Value };
        }
        if (largestDifference == '\0') return null;
        string? data = ReadCalendar(format.BaseLocale, CalendarResource(format.Calendar), "range", $"/{skeleton}/{largestDifference}");
        if (data is null) return null;
        const string latestFirst = "latestFirst:";
        const string earliestFirst = "earliestFirst:";
        bool reversed = data.StartsWith(latestFirst, StringComparison.Ordinal);
        if (reversed) data = data[latestFirst.Length..];
        else if (data.StartsWith(earliestFirst, StringComparison.Ordinal)) data = data[earliestFirst.Length..];

        DateSettings interval = format with { Pattern = TokenizeDatePattern(data).ToArray() };
        IReadOnlyList<FormatPart> startParts = DateParts(interval, reversed ? end : start);
        IReadOnlyList<FormatPart> endParts = DateParts(interval, reversed ? start : end);
        if (startParts.Count != endParts.Count) return null;
        HashSet<string> repeated = startParts.Where(part => part.Type != "literal").GroupBy(part => part.Type)
            .Where(group => group.Skip(1).Any()).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        if (repeated.Count == 0) return null;
        HashSet<string> seen = new(StringComparer.Ordinal);
        FormatPart[] result = new FormatPart[startParts.Count];
        for (int i = 0; i < result.Length; i++)
        {
            FormatPart part = startParts[i];
            if (part.Type != endParts[i].Type) return null;
            if (!repeated.Contains(part.Type))
                result[i] = part with { Source = "shared" };
            else
            {
                bool firstAppearance = seen.Add(part.Type);
                result[i] = (firstAppearance ? part : endParts[i]) with
                {
                    Source = firstAppearance != reversed ? "startRange" : "endRange",
                };
            }
        }
        for (int i = 1; i + 1 < result.Length; i++)
            if (result[i].Type == "literal" && result[i - 1].Source == result[i + 1].Source)
                result[i] = result[i] with { Source = result[i - 1].Source };
        return result;
    }

    private enum DateDefaults { Date, DateOnly, Time, All }
    private sealed record ZoneSettings(string Name, TimeZoneInfo? Zone, TimeSpan? FixedOffset, IanaTimeZones? Rules = null)
    {
        internal IanaTimeZones.ZoneOffset OffsetAt(double time)
        {
            if (Rules is not null) return Rules.At(time);
            if (FixedOffset is TimeSpan offset) return new(offset, false);
            if (time is < -62135596800000d or > 253402300799999d) return new(Zone!.BaseUtcOffset, false);
            DateTimeOffset utc = DateTimeOffset.FromUnixTimeMilliseconds((long)time);
            return new(Zone!.GetUtcOffset(utc), Zone.IsDaylightSavingTime(utc));
        }
    }
    private sealed record DateSettings(string Locale, string BaseLocale, string Calendar, string NumberingSystem,
        ZoneSettings Zone, string? HourCycle, string? DateStyle, string? TimeStyle, Dictionary<string, string> Fields,
        DateToken[] Pattern, NumberSymbols Symbols);
    private sealed class DateTimeFormatValue(IValue prototype, DateSettings options) : ObjectValue(prototype)
    {
        internal DateSettings Options { get; } = options;
        internal NativeFunction? BoundFormat { get; set; }
    }
}

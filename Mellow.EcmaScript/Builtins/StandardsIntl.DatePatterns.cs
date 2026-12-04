using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private static readonly string[] dayCodes = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    private static string BuildDatePattern(string locale, string calendar, Dictionary<string, string> fields,
        string? dateStyle, string? timeStyle, string cycle, string matcher)
    {
        string resource = CalendarResource(calendar);
        if (dateStyle is not null || timeStyle is not null)
        {
            string date = dateStyle is null ? "" : ReadCalendar(locale, resource, "style", "/date/" + dateStyle) ?? "M/d/y";
            string time = timeStyle is null ? "" : ReadCalendar(locale, resource, "style", "/time/" + timeStyle) ?? "HH:mm:ss";
            if (timeStyle is not null) time = ApplyCycle(locale, resource, time, cycle);
            return Combine(date, time, dateStyle ?? "medium");
        }

        Dictionary<string, string> dateOptions = fields.Where(pair => dateFields.Take(5).Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Dictionary<string, string> timeOptions = fields.Where(pair => !dateOptions.ContainsKey(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        if (dateOptions.Count == 0) return Select(timeOptions, time: true);
        if (timeOptions.Count == 0) return Select(dateOptions, time: false);
        return Combine(Select(dateOptions, time: false), Select(timeOptions, time: true), "medium");

        string Combine(string date, string time, string style)
        {
            if (date.Length == 0) return time;
            if (time.Length == 0) return date;
            string key = "/dateTime/" + style;
            string combination = ReadCalendar(locale, resource, "style", key + (style is "full" or "long" ? "/atTime" : "/standard"))
                ?? ReadCalendar(locale, resource, "style", key + "/standard") ?? "{1}, {0}";
            return combination.Replace("{1}", date, StringComparison.Ordinal).Replace("{0}", time, StringComparison.Ordinal);
        }

        string Select(Dictionary<string, string> selected, bool time)
        {
            if (selected.Count == 0) return "";
            if (selected.Count == 1 && selected.TryGetValue("dayPeriod", out string? period))
                return FieldPattern("dayPeriod", period, cycle);
            Dictionary<string, string> match = new(selected, StringComparer.Ordinal);
            bool implicitPeriod = match.ContainsKey("hour") && TwelveHour(cycle) && !match.ContainsKey("dayPeriod");
            if (implicitPeriod) match["dayPeriod"] = "short";
            string requestedSkeleton = string.Concat(dateFields.Where(field => match.ContainsKey(field) && (!implicitPeriod || field != "dayPeriod"))
                .Select(field => FieldPattern(field, match[field], cycle)));
            (string Key, string Pattern)[] candidates = dateSkeletons.GetOrAdd((locale, resource), entry =>
            {
                return IntlFormats.Prefix(entry.Locale, $"date/skeleton/{entry.Calendar}/")
                    .Concat(entry.Calendar == "gregorian" ? Enumerable.Empty<KeyValuePair<string, string>>() :
                        IntlFormats.Prefix(entry.Locale, "date/skeleton/gregorian/"))
                    .Where(pair => pair.Key.EndsWith("/other", StringComparison.Ordinal))
                    .Select(pair => (pair.Key[..^6], pair.Value)).DistinctBy(pair => pair.Item1).ToArray();
            });
            string? best = null;
            int bestPenalty = int.MaxValue;
            foreach ((string key, string candidate) in candidates)
            {
                DateToken[] tokens = TokenizeDatePattern(candidate).Where(token => token.Field is not null).ToArray();
                if (calendar is "chinese" or "dangi" && match.ContainsKey("year") &&
                    !tokens.Any(token => token.Symbol == 'r' || match.Count == 1 && token.Symbol == 'U')) continue;
                if (implicitPeriod && !tokens.Any(token => token.Symbol is 'a' or 'b')) continue;
                if (key == requestedSkeleton)
                {
                    best = candidate;
                    break;
                }
                if (tokens.Any(token => token.Field is "hour" && TwelveHour(cycle) != (token.Symbol is 'h' or 'K'))) continue;
                int penalty = 0;
                foreach ((string field, string width) in match)
                {
                    int wanted = FieldPattern(field, width, cycle).Length;
                    DateToken? found = tokens.FirstOrDefault(token => token.Field == field);
                    penalty += found is null ? 120 : Math.Abs(wanted - found.Width);
                }
                penalty += tokens.Count(token => !match.ContainsKey(token.Field!) && !(token.Field == "era" && calendar != "gregory")) * 20;
                if (penalty >= bestPenalty) continue;
                best = candidate;
                bestPenalty = penalty;
            }
            if (best is null || bestPenalty >= 120 && !match.Keys.All(field => TokenizeDatePattern(best).Any(token => token.Field == field)))
                return Fallback(match, time, implicitPeriod);
            return Adjust(best, match, cycle, matcher == "best fit");
        }

        string Fallback(Dictionary<string, string> chosen, bool time, bool implicitPeriod)
        {
            if (time)
            {
                string[] clockParts = new[] { "hour", "minute", "second" }.Where(chosen.ContainsKey).ToArray();
                string result = string.Join(':', clockParts.Select(name => FieldPattern(name,
                    PaddedClockField(name, clockParts.Length, cycle) ? "2-digit" : chosen[name], cycle)));
                if (chosen.TryGetValue("fractionalSecondDigits", out string? fraction))
                    result += (result.Length == 0 ? "" : ".") + FieldPattern("fractionalSecondDigits", fraction, cycle);
                if (chosen.TryGetValue("dayPeriod", out string? width)) result += " " + (implicitPeriod ? "a" : FieldPattern("dayPeriod", width, cycle));
                if (chosen.TryGetValue("timeZoneName", out string? zone)) result += " " + FieldPattern("timeZoneName", zone, cycle);
                return result.Trim();
            }
            string order = LocaleCulture(IntlLocaleId.Parse(locale)).DateTimeFormat.ShortDatePattern;
            string[] core = order.IndexOf('y') < order.IndexOf('M') && order.IndexOf('y') < order.IndexOf('d') ? ["year", "month", "day"] :
                order.IndexOf('M') < order.IndexOf('d') ? ["month", "day", "year"] : ["day", "month", "year"];
            bool namedMonth = chosen.TryGetValue("month", out string? style) && style is "long" or "short" or "narrow";
            string pattern = string.Join(namedMonth ? " " : "/", core.Where(chosen.ContainsKey)
                .Select(field => FieldPattern(field, chosen[field], cycle)));
            if (chosen.TryGetValue("weekday", out string? weekday))
                pattern = FieldPattern("weekday", weekday, cycle) + (pattern.Length == 0 ? "" : ", " + pattern);
            if (chosen.TryGetValue("era", out string? era)) pattern += " " + FieldPattern("era", era, cycle);
            return pattern.Trim();
        }
    }

    private static string Adjust(string pattern, Dictionary<string, string> fields, string cycle, bool bestFit)
    {
        StringBuilder result = new();
        int clockFields = fields.Keys.Count(field => field is "hour" or "minute" or "second");
        foreach (DateToken token in TokenizeDatePattern(pattern))
        {
            if (token.Symbol is null)
            {
                if (token.Text.Length == 0) continue;
                result.Append(QuoteDateLiteral(token.Text));
            }
            else if (token.Field is string field && fields.TryGetValue(field, out string? value))
            {
                string replacement = FieldPattern(field, value, cycle);
                if (PaddedClockField(field, clockFields, cycle)) replacement = new string(replacement[0], Math.Max(2, token.Width));
                if (field == "dayPeriod" && token.Symbol == 'a') replacement = "a";
                if (field == "hour" && bestFit && token.Width == 2 && !TwelveHour(cycle)) replacement = new string(replacement[0], 2);
                if (field == "month" && token.Symbol == 'L') replacement = new string('L', replacement.Length);
                if (field == "year" && token.Symbol is 'r' or 'U') replacement = token.Text;
                result.Append(replacement);
            }
            else result.Append(token.Text);
        }
        return result.ToString();
    }

    private static bool PaddedClockField(string field, int clockFields, string cycle) => clockFields > 1 &&
        (field is "minute" or "second" || field == "hour" && !TwelveHour(cycle));

    private static string ApplyCycle(string locale, string calendar, string pattern, string cycle)
    {
        bool twelve = TwelveHour(cycle);
        DateToken[] original = TokenizeDatePattern(pattern).ToArray();
        bool wasTwelve = original.Any(token => token.Symbol is 'h' or 'K');
        bool period = original.Any(token => token.Field == "dayPeriod");
        if (twelve != wasTwelve && original.Any(token => token.Field == "hour"))
        {
            string key = twelve ? "h" : "H";
            if (original.Any(token => token.Field == "minute")) key += "m";
            if (original.Any(token => token.Field == "second")) key += "s";
            string zone = original.FirstOrDefault(token => token.Field == "timeZoneName")?.Text ?? "";
            string? substitute = ReadCalendar(locale, calendar, "skeleton", "/" + key + "/other");
            if (substitute is not null)
            {
                pattern = substitute + (zone.Length == 0 ? "" : " " + zone);
                original = TokenizeDatePattern(pattern).ToArray();
                period = original.Any(token => token.Field == "dayPeriod");
            }
        }
        StringBuilder result = new();
        for (int index = 0; index < original.Length; index++)
        {
            DateToken token = original[index];
            if (token.Field == "hour") result.Append(new string(HourSymbol(cycle), twelve ? Math.Min(token.Width, 2) : 2));
            else if (token.Field == "dayPeriod" && !twelve) continue;
            else if (token.Symbol is null)
            {
                if (!twelve && token.Text.All(char.IsWhiteSpace) && index + 1 < original.Length && original[index + 1].Field == "dayPeriod") continue;
                result.Append(QuoteDateLiteral(token.Text));
            }
            else result.Append(token.Text);
        }
        if (twelve && !period) result.Append(" a");
        return result.ToString();
    }

    private static string QuoteDateLiteral(string text) =>
        text.All(character => !char.IsAsciiLetter(character) && character != '\'') ? text :
            "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static char HourSymbol(string cycle) => cycle switch { "h11" => 'K', "h12" => 'h', "h24" => 'k', _ => 'H' };

    private static string FieldPattern(string field, string width, string cycle)
    {
        char symbol = field switch
        {
            "weekday" => 'E', "era" => 'G', "year" => 'y', "month" => 'M', "day" => 'd', "dayPeriod" => 'B',
            "hour" => HourSymbol(cycle), "minute" => 'm', "second" => 's', "fractionalSecondDigits" => 'S',
            _ => width.EndsWith("Offset", StringComparison.Ordinal) ? 'O' : width.EndsWith("Generic", StringComparison.Ordinal) ? 'v' : 'z',
        };
        int length = field == "fractionalSecondDigits" ? int.Parse(width, CultureInfo.InvariantCulture) :
            field == "timeZoneName" ? width.StartsWith("long", StringComparison.Ordinal) ? 4 : 1 :
            width switch { "2-digit" => 2, "short" => 3, "long" => 4, "narrow" => 5, _ => 1 };
        return new string(symbol, length);
    }

    private static string CalendarResource(string calendar) => calendar is "gregory" or "iso8601" ? "gregorian" : calendar;

    private static string? ReadCalendar(string locale, string calendar, string family, string suffix) =>
        IntlFormats.Read(locale, "date/" + family + "/" + calendar + suffix) ??
        (calendar == "gregorian" ? null : IntlFormats.Read(locale, "date/" + family + "/gregorian" + suffix));

    private sealed record DateToken(char? Symbol, string Text)
    {
        internal int Width => Text.Length;
        internal string? Field => Symbol switch
        {
            'G' => "era", 'y' or 'Y' or 'u' or 'r' or 'U' => "year", 'M' or 'L' => "month", 'd' => "day",
            'E' or 'c' or 'e' => "weekday", 'a' or 'b' or 'B' => "dayPeriod", 'h' or 'H' or 'k' or 'K' => "hour",
            'm' => "minute", 's' => "second", 'S' => "fractionalSecondDigits", 'z' or 'Z' or 'O' or 'v' or 'V' => "timeZoneName", _ => null,
        };
    }

    private static IEnumerable<DateToken> TokenizeDatePattern(string pattern)
    {
        StringBuilder literal = new();
        bool quoted = false;
        for (int index = 0; index < pattern.Length; index++)
        {
            char value = pattern[index];
            if (value == '\'')
            {
                if (index + 1 < pattern.Length && pattern[index + 1] == '\'') { literal.Append('\''); index++; }
                else quoted = !quoted;
                continue;
            }
            if (quoted || !char.IsAsciiLetter(value)) { literal.Append(value); continue; }
            if (literal.Length > 0)
            {
                yield return new DateToken(null, literal.ToString());
                literal.Clear();
            }
            int first = index;
            while (index + 1 < pattern.Length && pattern[index + 1] == value) index++;
            yield return new DateToken(value, pattern[first..(index + 1)]);
        }
        if (literal.Length != 0) yield return new DateToken(null, literal.ToString());
    }

    private static IReadOnlyList<FormatPart> DateParts(DateSettings format, double time)
    {
        (TimeSpan offset, bool daylight) = format.Zone.OffsetAt(time);
        double localTime = time + offset.TotalMilliseconds;
        var date = DateValue.Components(localTime);
        Calendar calendar = ConcreteCalendar(format.Calendar);
        long year = date.Year <= 0 ? 1 - date.Year : date.Year;
        int month = date.Month + 1;
        int day = date.Day;
        int era = date.Year <= 0 ? 0 : 1;
        bool leapMonth = false;
        if (format.Calendar is not ("gregory" or "iso8601") && localTime is >= -62135596800000d and <= 253402300799999d)
        {
            DateTime instant = DateTimeOffset.FromUnixTimeMilliseconds((long)localTime).DateTime;
            if (calendar is EastAsianLunisolarCalendar && (instant < calendar.MinSupportedDateTime || instant > calendar.MaxSupportedDateTime))
                calendar = format.Calendar == "chinese" ? new KoreanLunisolarCalendar() : new ChineseLunisolarCalendar();
            if (instant >= calendar.MinSupportedDateTime && instant <= calendar.MaxSupportedDateTime)
            {
                year = calendar.GetYear(instant);
                month = calendar.GetMonth(instant);
                day = calendar.GetDayOfMonth(instant);
                era = calendar.GetEra(instant);
                if (calendar is EastAsianLunisolarCalendar lunar)
                {
                    int leap = lunar.GetLeapMonth((int)year, era);
                    leapMonth = leap != 0 && month == leap;
                    if (leap != 0 && month >= leap) month--;
                }
            }
        }
        string resource = CalendarResource(format.Calendar);
        List<FormatPart> parts = [];
        foreach (DateToken token in format.Pattern)
        {
            char symbol = token.Symbol ?? '\0';
            int width = token.Width;
            string field = token.Field ?? "literal";
            string value;
            switch (symbol)
            {
                case 'y' or 'Y':
                    value = DigitsFor(width == 2 ? year % 100 : year, width == 2 ? 2 : 1);
                    if (calendar is EastAsianLunisolarCalendar) field = "relatedYear";
                    break;
                case 'u' or 'r':
                    value = DigitsFor(symbol == 'r' && calendar is EastAsianLunisolarCalendar ? year : date.Year, width == 2 ? 2 : 1);
                    if (symbol == 'r') field = "relatedYear";
                    break;
                case 'U':
                    int cycle = (int)(((year - 1984) % 60 + 60) % 60);
                    value = ReadCalendar(format.BaseLocale, resource, "yearName",
                        "/" + NameWidth(width) + "/" + (cycle + 1).ToString(CultureInfo.InvariantCulture)) ??
                        "甲乙丙丁戊己庚辛壬癸"[cycle % 10].ToString() + "子丑寅卯辰巳午未申酉戌亥"[cycle % 12];
                    field = "yearName";
                    break;
                case 'M' or 'L':
                    value = width < 3 ? DigitsFor(month, width) : MonthName(symbol, width, month, leapMonth);
                    break;
                case 'd':
                    value = DigitsFor(day, width);
                    break;
                case 'G':
                    value = EraName(width);
                    break;
                case 'c' or 'e' or 'E':
                    value = DateName("days", symbol == 'c' ? "stand-alone" : "format", NameWidth(width), dayCodes[date.Weekday]) ??
                        CultureInfo.GetCultureInfo(format.BaseLocale).DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)date.Weekday);
                    break;
                case 'h' or 'H' or 'K' or 'k':
                    int hour = symbol switch
                    {
                        'K' => date.Hours % 12, 'h' => (date.Hours + 11) % 12 + 1, 'k' => (date.Hours + 23) % 24 + 1, _ => date.Hours,
                    };
                    value = DigitsFor(hour, width);
                    break;
                case 'm':
                    value = DigitsFor(date.Minutes, width);
                    break;
                case 's':
                    value = DigitsFor(date.Seconds, width);
                    break;
                case 'S':
                    field = "fractionalSecond";
                    value = format.Symbols.Localize(date.Milliseconds.ToString("D3", CultureInfo.InvariantCulture)[..Math.Min(width, 3)]);
                    break;
                case 'a' or 'b' or 'B':
                    value = DayPeriod(symbol, width, date.Hours, date.Minutes, date.Seconds, date.Milliseconds);
                    break;
                case 'z' or 'Z' or 'O' or 'V' or 'v':
                    value = ZoneName(format, daylight, offset, symbol, width);
                    break;
                default:
                    value = token.Text;
                    if (symbol == '\0' && value == "." && parts.LastOrDefault()?.Type == "second")
                        value = format.Symbols.Decimal;
                    break;
            }
            if (value.Length != 0) parts.Add(new FormatPart(field, value));
        }
        return parts;

        string DigitsFor(long number, int minimum) =>
            format.Symbols.Localize(number.ToString("D" + minimum.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

        string? DateName(string family, string context, string width, string key) =>
            ReadCalendar(format.BaseLocale, resource, "names", $"/{family}/{context}/{width}/{key}/standard");

        string MonthName(char symbol, int width, int number, bool leap)
        {
            string text = DateName("months", symbol == 'L' ? "stand-alone" : "format", NameWidth(width),
                number.ToString(CultureInfo.InvariantCulture)) ?? DigitsFor(number, 1);
            return leap ? "闰" + text : text;
        }

        string EraName(int width)
        {
            string collection = width >= 5 ? "eraNarrow" : width == 4 ? "eraNames" : "eraAbbr";
            int id = format.Calendar == "japanese" ? era + 231 : era;
            return ReadCalendar(format.BaseLocale, resource, "era",
                "/" + collection + "/" + id.ToString(CultureInfo.InvariantCulture) + "/standard") ?? (era == 0 ? "BC" : "AD");
        }

        string DayPeriod(char symbol, int width, int hour, int minute, int second, int milliseconds)
        {
            string fallback = hour < 12 ? "am" : "pm";
            string style = NameWidth(width);
            int clock = hour * 60 + minute;
            if (symbol != 'a' && second == 0 && milliseconds == 0)
            {
                foreach ((string key, string at) in IntlFormats.Prefix(format.BaseLocale, "date/period/at/"))
                    if ((symbol == 'b' || key != "midnight") && clock == Minutes(at) &&
                        DateName("dayPeriods", "format", style, key) is string exact) return exact;
            }
            if (symbol == 'B')
            {
                foreach ((string key, string range) in IntlFormats.Prefix(format.BaseLocale, "date/period/range/"))
                {
                    int start = Minutes(range[..5]), end = Minutes(range[6..]);
                    bool contains = start < end ? clock >= start && clock < end : clock >= start || clock < end;
                    if (contains && DateName("dayPeriods", "format", style, key) is string flexible) return flexible;
                }
            }
            return DateName("dayPeriods", "format", style, fallback) ?? (hour < 12 ? "AM" : "PM");

            static int Minutes(string value) => int.Parse(value.AsSpan(0, 2), CultureInfo.InvariantCulture) * 60 +
                int.Parse(value.AsSpan(3, 2), CultureInfo.InvariantCulture);
        }
    }

    private static string NameWidth(int width) => width >= 5 ? "narrow" : width == 4 ? "wide" : "abbreviated";

    private static Calendar ConcreteCalendar(string calendar) => calendar switch
    {
        "buddhist" => new ThaiBuddhistCalendar(),
        "chinese" => new ChineseLunisolarCalendar(),
        "dangi" => new KoreanLunisolarCalendar(),
        "hebrew" => new HebrewCalendar(),
        "islamic" or "islamic-civil" => new HijriCalendar { HijriAdjustment = 0 },
        "islamic-tbla" => new HijriCalendar { HijriAdjustment = -1 },
        "islamic-umalqura" => new UmAlQuraCalendar(),
        "japanese" => new JapaneseCalendar(),
        "persian" => new PersianCalendar(),
        "roc" => new TaiwanCalendar(),
        _ => new GregorianCalendar(),
    };

    private static string ZoneName(DateSettings format, bool daylight, TimeSpan offset, char symbol, int width)
    {
        string locale = format.BaseLocale;
        if (symbol is 'v' or 'z' && format.Zone.FixedOffset is null)
        {
            string variant = symbol == 'v' ? "generic" : daylight ? "daylight" : "standard";
            string size = width >= 4 ? "long" : "short";
            string? name = IntlFormats.Read(locale, $"zone/zone/{format.Zone.Name}/{size}/{variant}");
            if (name is not null) return name;
            if (format.Zone.Name == "UTC") return width >= 4 ?
                IntlFormats.Read(locale, "zone/zone/Etc/UTC/long/standard") ?? "Coordinated Universal Time" : "UTC";
            if (IntlFormats.Metazone(format.Zone.Name) is string metazone)
            {
                name = IntlFormats.Read(locale, $"zone/metazone/{metazone}/{size}/{variant}");
                if (name is not null) return name;
            }
        }
        if (offset == TimeSpan.Zero) return IntlFormats.Read(locale, "zone/pattern/gmtZeroFormat") ?? "GMT";
        string pattern = IntlFormats.Read(locale, "zone/pattern/gmtFormat") ?? "GMT{0}";
        string plus = offset < TimeSpan.Zero ? format.Symbols.Minus : format.Symbols.Plus;
        offset = offset.Duration();
        string hour = offset.Hours.ToString(width >= 4 ? "D2" : "D", CultureInfo.InvariantCulture);
        string minute = offset.Minutes == 0 && width < 4 ? "" : ":" + offset.Minutes.ToString("D2", CultureInfo.InvariantCulture);
        return pattern.Replace("{0}", plus + format.Symbols.Localize(hour + minute), StringComparison.Ordinal);
    }
}

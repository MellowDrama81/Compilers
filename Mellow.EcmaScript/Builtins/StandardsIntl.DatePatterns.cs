using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private static readonly string[] dayCodes = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];
    private static readonly Lazy<((long Year, int Month, int Day) Start, int Era)[]> japaneseEras = new(() =>
        IntlFormats.Prefix("root", "date/japaneseEra/").Select(entry =>
        {
            string[] date = entry.Value.Split('-');
            return ((long.Parse(date[0], CultureInfo.InvariantCulture), int.Parse(date[1], CultureInfo.InvariantCulture),
                int.Parse(date[2], CultureInfo.InvariantCulture)), int.Parse(entry.Key, CultureInfo.InvariantCulture));
        }).OrderByDescending(entry => entry.Item1).ToArray());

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
                return CalendarChain(entry.Calendar, "skeleton", "")
                    .SelectMany(source => IntlFormats.Prefix(entry.Locale, $"date/skeleton/{source}/"))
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
                // UTS #35 adjusts a field's width but never turns a numeric month into a name or the reverse:
                // the skeleton MMMd matches the Chinese pattern M月d日, whose month stays numeric.
                if (field == "month" && token.Width < 3 != replacement.Length < 3) replacement = token.Text;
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
            // Keep the locale's hour width (Japanese H:mm:ss) unless the pattern changes between 12- and 24-hour clocks.
            if (token.Field == "hour") result.Append(new string(HourSymbol(cycle), twelve ? Math.Min(token.Width, 2) :
                wasTwelve ? 2 : Math.Min(token.Width, 2)));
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
        CalendarChain(calendar, family, suffix).Select(source => IntlFormats.Read(locale, "date/" + family + "/" + source + suffix))
            .FirstOrDefault(value => value is not null);

    /// <summary>
    /// The calendars whose data a calendar falls back to, following the root locale's aliases: an Islamic variant
    /// uses the Islamic data, Dangi the Chinese and Amete Alem the Ethiopic; then, for date patterns, most calendars
    /// use the generic calendar (patterns with an era) and everything else uses the Gregorian data.
    /// </summary>
    private static IEnumerable<string> CalendarChain(string calendar, string family, string suffix)
    {
        yield return calendar;
        if (calendar == "gregorian") yield break;
        string? parent = calendar.StartsWith("islamic-", StringComparison.Ordinal) ? "islamic" :
            calendar == "dangi" ? "chinese" : calendar == "ethiopic-amete-alem" ? "ethiopic" : null;
        if (parent is not null) yield return parent;
        bool datePattern = family is "skeleton" or "range" or "interval" ||
            family == "style" && !suffix.StartsWith("/time/", StringComparison.Ordinal);
        if (datePattern && (parent ?? calendar) is not ("chinese" or "generic")) yield return "generic";
        yield return "gregorian";
    }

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
        long year = date.Year;
        int month = date.Month + 1;
        int day = date.Day;
        int era = date.Year <= 0 ? 0 : 1;
        bool leapMonth = false;
        if (format.Calendar == "buddhist")
        {
            year += 543;
            era = 0;
        }
        else if (format.Calendar == "roc")
        {
            year -= 1911;
            era = year > 0 ? 1 : 0;
        }
        else if (format.Calendar is "islamic-civil" or "islamic-tbla" ||
            format.Calendar.StartsWith("islamic", StringComparison.Ordinal) && !WithinCalendar(calendar, localTime))
        {
            (year, month, day) = IslamicTabularDate(localTime, format.Calendar == "islamic-tbla");
            era = year > 0 ? 0 : 1;
        }
        else if (format.Calendar == "hebrew")
        {
            (year, month, day, leapMonth) = HebrewDate(localTime);
            era = 0;
        }
        else if (format.Calendar == "japanese")
        {
            var localDate = (year, month, day);
            var selectedEra = japaneseEras.Value.FirstOrDefault(entry => localDate.CompareTo(entry.Start) >= 0);
            era = selectedEra.Start.Year == 0 ? -1 : selectedEra.Era;
            if (era >= 0) year -= selectedEra.Start.Year - 1;
        }
        else if (format.Calendar == "persian" && !WithinCalendar(calendar, localTime))
        {
            (year, month, day) = PersianCycleDate(localTime, calendar);
            era = 0;
        }
        else if (calendar is EastAsianLunisolarCalendar lunar)
        {
            if (WithinCalendar(lunar, localTime))
            {
                DateTime instant = DateTimeOffset.FromUnixTimeMilliseconds((long)localTime).DateTime;
                year = lunar.GetYear(instant);
                month = lunar.GetMonth(instant);
                day = lunar.GetDayOfMonth(instant);
                era = lunar.GetEra(instant);
                int leap = lunar.GetLeapMonth((int)year, era);
                leapMonth = leap != 0 && month == leap;
                if (leap != 0 && month >= leap) month--;
            }
            else
                (year, month, day, leapMonth) = EastAsianCalendar.GetDate(localTime, date.Year, format.Calendar == "dangi");
        }
        else if (format.Calendar is not ("gregory" or "iso8601") && WithinCalendar(calendar, localTime))
        {
            DateTime instant = DateTimeOffset.FromUnixTimeMilliseconds((long)localTime).DateTime;
            year = calendar.GetYear(instant);
            month = calendar.GetMonth(instant);
            day = calendar.GetDayOfMonth(instant);
            era = 0;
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
                    bool related = calendar is EastAsianLunisolarCalendar;
                    long displayYear = !related && year <= 0 ? 1 - year : year;
                    value = DigitsFor(width == 2 ? displayYear % 100 : displayYear, width == 2 ? 2 : 1);
                    if (related) field = "relatedYear";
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
                    value = MonthValue(symbol, width, month, leapMonth);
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
            CalendarName(format.BaseLocale, resource, family, context, width, key, "standard");

        string MonthValue(char symbol, int width, int number, bool leap)
        {
            string context = symbol == 'L' ? "stand-alone" : "format";
            string nameWidth = NameWidth(width);
            string key = number.ToString(CultureInfo.InvariantCulture);
            string text = width < 3 ? DigitsFor(number, width) :
                CalendarName(format.BaseLocale, resource, "months", context, nameWidth, key,
                    format.Calendar == "hebrew" && leap && number == 7 ? "leap" : "standard") ??
                DigitsFor(number, 1);
            if (!leap || calendar is not EastAsianLunisolarCalendar) return text;
            string pattern = (width < 3 ? LeapTemplate("numeric", "all") :
                LeapTemplate(context, nameWidth) ?? LeapTemplate("format", "wide")) ?? "{0}bis";
            return pattern.Replace("{0}", text, StringComparison.Ordinal);

            string? LeapTemplate(string patternContext, string patternWidth) =>
                IntlFormats.Read(format.BaseLocale, $"date/monthPattern/{resource}/{patternContext}/{patternWidth}/leap") ??
                (resource == "dangi" ? IntlFormats.Read(format.BaseLocale,
                    $"date/monthPattern/chinese/{patternContext}/{patternWidth}/leap") : null);
        }

        string EraName(int width)
        {
            string collection = width >= 5 ? "eraNarrow" : width == 4 ? "eraNames" : "eraAbbr";
            int id = format.Calendar == "japanese" && era < 0 ? date.Year > 0 ? 1 : 0 : era;
            string suffix = "/" + id.ToString(CultureInfo.InvariantCulture) + "/standard";
            string family = resource == "japanese" && era < 0 ? "gregorian" :
                resource.StartsWith("islamic-", StringComparison.Ordinal) ? "islamic" : resource;
            string prefix = "date/era/" + family + "/";
            return IntlFormats.Read(format.BaseLocale, prefix + collection + suffix) ??
                IntlFormats.Read(format.BaseLocale, prefix + "eraAbbr" + suffix) ??
                (era == 0 ? "BC" : "AD");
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

    /// <summary>
    /// A month, weekday or day period name, following the root locale's aliases when the locale has no name of that
    /// context and width: abbreviated names fall back to wide ones, stand-alone names to format ones, and so on.
    /// </summary>
    private static string? CalendarName(string locale, string calendar, string family, string context, string width, string key,
        string variant)
    {
        for (int step = 0; step < 4; step++)
        {
            if (ReadCalendar(locale, calendar, "names", $"/{family}/{context}/{width}/{key}/{variant}") is string name) return name;
            (string? nextContext, string nextWidth) = (family, context, width) switch
            {
                ("dayPeriods", "format", "narrow" or "wide") => ("format", "abbreviated"),
                ("dayPeriods", "stand-alone", "abbreviated") => ("format", "abbreviated"),
                ("dayPeriods", "stand-alone", _) => ("stand-alone", "abbreviated"),
                (_, "format", "abbreviated") => ("format", "wide"),
                (_, "format", "narrow") => ("stand-alone", "narrow"),
                (_, "format", "short") => ("format", "abbreviated"),
                (_, "stand-alone", _) => ("format", width),
                _ => (null, width),
            };
            if (nextContext is null) return null;
            (context, width) = (nextContext, nextWidth);
        }
        return null;
    }

    private static string NameWidth(int width) => width >= 5 ? "narrow" : width == 4 ? "wide" : "abbreviated";

    private static bool WithinCalendar(Calendar calendar, double time) =>
        time >= new DateTimeOffset(calendar.MinSupportedDateTime, TimeSpan.Zero).ToUnixTimeMilliseconds() &&
        time <= new DateTimeOffset(calendar.MaxSupportedDateTime, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static (long Year, int Month, int Day) IslamicTabularDate(double time, bool astronomicalEpoch)
    {
        long epoch = DateValue.DaysFromCivil(622, 7, astronomicalEpoch ? 18 : 19);
        long days = (long)Math.Floor(time / DateValue.MsPerDay) - epoch;
        long year = (long)Math.Floor((30 * days + 10646) / 10631.0);
        int dayOfYear = (int)(days - (354 * (year - 1) + (long)Math.Floor((3 + 11 * year) / 30.0)));
        int month = 1;
        while (month < 12)
        {
            int monthLength = month % 2 == 1 ? 30 : 29;
            if (dayOfYear < monthLength) break;
            dayOfYear -= monthLength;
            month++;
        }
        return (year, month, dayOfYear + 1);
    }

    private static (long Year, int Month, int Day, bool LeapYear) HebrewDate(double time)
    {
        const long epoch = -2092590;
        long days = (long)Math.Floor(time / DateValue.MsPerDay) - epoch;
        long year = (long)Math.Floor(days / (235.0 * 765433 / (19 * 25920))) + 1;
        while (NewYear(year) > days) year--;
        while (NewYear(year + 1) <= days) year++;
        long start = NewYear(year);
        int yearLength = (int)(NewYear(year + 1) - start);
        bool leap = yearLength >= 383;
        int day = (int)(days - start);
        for (int month = 1; month < 13; month++)
        {
            int length = month switch
            {
                2 => yearLength % 10 == 5 ? 30 : 29,
                3 => yearLength % 10 == 3 ? 29 : 30,
                6 => leap ? 30 : 0,
                1 or 5 or 8 or 10 or 12 => 30,
                _ => 29,
            };
            if (day < length) return (year, month, day + 1, leap);
            day -= length;
        }
        return (year, 13, day + 1, leap);

        // Molad of Tishri and the postponements described in Calendrical Calculations.
        static long NewYear(long year)
        {
            long previous = Candidate(year - 1);
            long current = Candidate(year);
            long next = Candidate(year + 1);
            return current + (next - current == 356 ? 2 : current - previous == 382 ? 1 : 0);
        }

        static long Candidate(long year)
        {
            long months = (long)Math.Floor((235 * year - 234) / 19.0);
            long day = (long)Math.Floor((12084 + months * 765433) / 25920.0);
            long weekday = ((day + 1) * 3 % 7 + 7) % 7;
            return weekday < 3 ? day + 1 : day;
        }
    }

    private static (long Year, int Month, int Day) PersianCycleDate(double time, Calendar calendar)
    {
        // Extend the year cycle from the nearest date the astronomical calendar
        // can provide. This keeps adjacent dates continuous across its limit.
        DateTime boundary = time < 0 ? calendar.MinSupportedDateTime : calendar.MaxSupportedDateTime;
        long boundaryDay = DateValue.DaysFromCivil(boundary.Year, boundary.Month, boundary.Day);
        long boundaryInCycle = YearStart(calendar.GetYear(boundary)) + calendar.GetDayOfYear(boundary) - 1;
        long days = (long)Math.Floor(time / DateValue.MsPerDay) - boundaryDay + boundaryInCycle;
        long year = (long)Math.Floor(days / (365 + 8 / 33.0)) + 1;
        if (YearStart(year) > days) year--;
        else if (YearStart(year + 1) <= days) year++;
        int dayOfYear = (int)(days - YearStart(year));
        return dayOfYear < 186 ? (year, dayOfYear / 31 + 1, dayOfYear % 31 + 1) :
            (year, (dayOfYear - 186) / 30 + 7, (dayOfYear - 186) % 30 + 1);

        static long YearStart(long year) => 365 * (year - 1) + (long)Math.Floor((8 * year + 21) / 33.0);
    }

    private static Calendar ConcreteCalendar(string calendar) => calendar switch
    {
        "chinese" => new ChineseLunisolarCalendar(),
        "dangi" => new KoreanLunisolarCalendar(),
        "islamic" => new HijriCalendar { HijriAdjustment = 0 },
        "islamic-umalqura" => new UmAlQuraCalendar(),
        "persian" => new PersianCalendar(),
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

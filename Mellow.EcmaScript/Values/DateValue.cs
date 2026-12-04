using System.Globalization;
using System.Text.RegularExpressions;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A date and time, as in JavaScript: a mutable count of milliseconds since 1970-01-01T00:00:00Z (or NaN for an
    /// invalid date), read and written in either UTC or the host's local time zone.
    /// </summary>
    /// <remarks>
    /// Calendar arithmetic is done directly on day numbers rather than with <see cref="DateTime"/>, which only covers
    /// years 1 to 9999; JavaScript dates span about ±270,000 years.
    /// </remarks>
    public class DateValue : IValue
    {
        public const double MsPerDay = 86400000;

        /// <summary>The largest time value a date can hold, ±100,000,000 days from 1970, as in JavaScript.</summary>
        public const double MaxTime = 8.64e15;
        private ObjectValue? properties;

        public DateValue(double time)
        {
            Time = TimeClip(time);
            if (Realm.Current.IsStandards) properties = new ObjectValue(Realm.Current.DatePrototype);
        }

        internal ObjectValue OwnPropertyStore => properties ??= new ObjectValue(Realm.Current.DatePrototype);

        /// <summary>Milliseconds since 1970-01-01T00:00:00Z, or NaN for an invalid date.</summary>
        public double Time { get; set; }

        public bool IsValid => !double.IsNaN(Time);

        public static DateValue Now() => new DateValue(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        /// <summary>The time value as a script value: an integer, or NaN for an invalid date.</summary>
        public IValue TimeValue => IsValid ? new IntegerValue((long)Time) : new NumberValue(double.NaN);

        public IValue this[IValue key]
        {
            get => properties is not null || Realm.Current.IsStandards ? OwnPropertyStore.Get(key, this)
                : key is StringValue name ? Builtins.DateMethods.Get(name.Value) : UndefinedValue.Instance;
            set
            {
                if (properties is null && !Realm.Current.IsStandards)
                    throw new Exception("Dates have no settable properties; use the set methods");
                if (!OwnPropertyStore.TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", $"Cannot set date property '{key}'"));
            }
        }

        // As in JavaScript, == compares dates by identity; compare getTime() to compare their values.
        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => IsValid ? FormatLocal(Time) : "Invalid Date";

        #region Time values

        /// <summary>Rounds towards zero, or NaN if out of range, as JavaScript's TimeClip does.</summary>
        public static double TimeClip(double time) =>
            double.IsFinite(time) && Math.Abs(time) <= MaxTime ? Math.Truncate(time) + 0.0 : double.NaN;

        /// <summary>
        /// A time value from calendar components, as JavaScript's MakeDay and MakeTime do. Components out of range
        /// roll over (month 12 is January of the next year, day 0 is the last day of the previous month), and years
        /// 0 to 99 are not adjusted here. The result is in the same frame as the input (UTC or local).
        /// </summary>
        public static double MakeTime(double year, double month, double day, double hours, double minutes, double seconds, double milliseconds)
        {
            double[] parts = { year, month, day, hours, minutes, seconds, milliseconds };
            if (parts.Any(part => !double.IsFinite(part))) return double.NaN;
            for (int i = 0; i < parts.Length; i++) parts[i] = Math.Truncate(parts[i]);

            double wholeYear = parts[0] + Math.Floor(parts[1] / 12);
            double monthInYear = Mod(parts[1], 12);
            if (Math.Abs(wholeYear) > 400000) return double.NaN;

            double days = DaysFromCivil((long)wholeYear, (int)monthInYear + 1, 1) + parts[2] - 1;
            return days * MsPerDay + parts[3] * 3600000 + parts[4] * 60000 + parts[5] * 1000 + parts[6];
        }

        /// <summary>Calendar components of a time value: year, month (0-11), day of month, hours, minutes, seconds, milliseconds and weekday (0 is Sunday).</summary>
        public static (long Year, int Month, int Day, int Hours, int Minutes, int Seconds, int Milliseconds, int Weekday) Components(double time)
        {
            double days = Math.Floor(time / MsPerDay);
            long msInDay = (long)(time - days * MsPerDay);
            (long year, int month, int day) = CivilFromDays((long)days);
            int weekday = (int)Mod(days + 4, 7);   // 1970-01-01 was a Thursday.
            return (year, month - 1, day,
                (int)(msInDay / 3600000), (int)(msInDay / 60000 % 60), (int)(msInDay / 1000 % 60), (int)(msInDay % 1000), weekday);
        }

        private static readonly AsyncLocal<TimeZoneInfo?> timeZoneOverride = new AsyncLocal<TimeZoneInfo?>();

        /// <summary>
        /// The time zone dates treat as local: the host's, unless <see cref="UseTimeZone"/> has set another for the
        /// current flow of execution.
        /// </summary>
        public static TimeZoneInfo LocalTimeZone => timeZoneOverride.Value ?? TimeZoneInfo.Local;

        /// <summary>
        /// Makes dates use <paramref name="zone"/> as local time until the result is disposed, e.g. to run a user's
        /// script in the user's time zone rather than the server's. The setting follows the current thread and its
        /// async continuations, so scripts running elsewhere at the same time aren't affected.
        /// </summary>
        public static IDisposable UseTimeZone(TimeZoneInfo zone)
        {
            TimeZoneInfo? previous = timeZoneOverride.Value;
            timeZoneOverride.Value = zone;
            return new TimeZoneScope(previous);
        }

        private sealed class TimeZoneScope : IDisposable
        {
            private readonly TimeZoneInfo? previous;
            private bool disposed;

            public TimeZoneScope(TimeZoneInfo? previous) => this.previous = previous;

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                timeZoneOverride.Value = previous;
            }
        }

        /// <summary>The local time zone's offset from UTC at <paramref name="utc"/>, in milliseconds.</summary>
        public static double LocalOffset(double utc)
        {
            TimeZoneInfo zone = LocalTimeZone;
            if (!IsInDateTimeRange(utc)) return zone.BaseUtcOffset.TotalMilliseconds;
            return zone.GetUtcOffset(DateTimeOffset.FromUnixTimeMilliseconds((long)utc)).TotalMilliseconds;
        }

        public static double ToLocal(double utc) => utc + LocalOffset(utc);

        /// <summary>
        /// The UTC time for a local time, resolving daylight saving changes as JavaScript does:
        /// <list type="bullet">
        /// <item>A local time that's skipped when clocks go forward uses the offset from before the change, so 2:30
        /// becomes 3:30.</item>
        /// <item>A local time that happens twice when clocks go back is the earlier of the two (still daylight time).
        /// .NET's GetUtcOffset would give the later one.</item>
        /// </list>
        /// </summary>
        public static double FromLocal(double local)
        {
            if (!double.IsFinite(local)) return double.NaN;
            TimeZoneInfo zone = LocalTimeZone;
            if (!IsInDateTimeRange(local)) return local - zone.BaseUtcOffset.TotalMilliseconds;

            DateTime localTime = new DateTime(DateTime.UnixEpoch.Ticks + (long)local * TimeSpan.TicksPerMillisecond, DateTimeKind.Unspecified);
            TimeSpan offset = zone.IsAmbiguousTime(localTime)
                ? zone.GetAmbiguousTimeOffsets(localTime).Max()
                : zone.GetUtcOffset(localTime);
            return local - offset.TotalMilliseconds;
        }

        private static bool IsInDateTimeRange(double time) =>
            time >= -62135596800000 && time <= 253402300799999;

        // Howard Hinnant's algorithms for converting between civil dates and day numbers (days since 1970-01-01).
        public static long DaysFromCivil(long year, int month, int day)
        {
            year -= month <= 2 ? 1 : 0;
            long era = (year >= 0 ? year : year - 399) / 400;
            long yearOfEra = year - era * 400;
            long dayOfYear = (153 * (month + (month > 2 ? -3 : 9)) + 2) / 5 + day - 1;
            long dayOfEra = yearOfEra * 365 + yearOfEra / 4 - yearOfEra / 100 + dayOfYear;
            return era * 146097 + dayOfEra - 719468;
        }

        public static (long Year, int Month, int Day) CivilFromDays(long days)
        {
            days += 719468;
            long era = (days >= 0 ? days : days - 146096) / 146097;
            long dayOfEra = days - era * 146097;
            long yearOfEra = (dayOfEra - dayOfEra / 1460 + dayOfEra / 36524 - dayOfEra / 146096) / 365;
            long dayOfYear = dayOfEra - (365 * yearOfEra + yearOfEra / 4 - yearOfEra / 100);
            long monthIndex = (5 * dayOfYear + 2) / 153;
            int day = (int)(dayOfYear - (153 * monthIndex + 2) / 5 + 1);
            int month = (int)(monthIndex < 10 ? monthIndex + 3 : monthIndex - 9);
            return (yearOfEra + era * 400 + (month <= 2 ? 1 : 0), month, day);
        }

        private static double Mod(double value, double divisor) => value - Math.Floor(value / divisor) * divisor;

        #endregion

        #region Parsing

        // ISO 8601 as JavaScript accepts it: a date, optionally a time, optionally a zone.
        private static readonly Regex isoFormat = new Regex(
            @"^(?<year>[+-]\d{6}|\d{4})(?:-(?<month>\d{2})(?:-(?<day>\d{2}))?)?" +
            @"(?:T(?<hour>\d{2}):(?<minute>\d{2})(?::(?<second>\d{2})(?:\.(?<fraction>\d{1,9}))?)?)?" +
            @"(?<zone>Z|[+-]\d{2}:\d{2})?\z",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.ECMAScript);

        private static readonly Regex displayedDate = new(
            @"^[A-Z][a-z]{2} (?<month>[A-Z][a-z]{2}) (?<day>\d{2}) (?<year>-?\d{4,6}) " +
            @"(?<hour>\d{2}):(?<minute>\d{2}):(?<second>\d{2}) GMT(?<sign>[+-])(?<offsetHour>\d{2})(?<offsetMinute>\d{2})(?: \([^\r\n]*\))?\z",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.ECMAScript);

        /// <summary>
        /// Parses a date as JavaScript's <c>Date.parse</c> does: ISO 8601 first (a date alone is UTC, a date and time
        /// without a zone is local), then other common formats such as <c>"Nov 30 2026 10:00"</c> (local unless they give
        /// a zone). Returns NaN if the text isn't a date.
        /// </summary>
        public static double Parse(string text)
        {
            text = text.Trim();
            Match iso = isoFormat.Match(text);
            if (iso.Success) return ParseIso(iso);

            Match displayed = displayedDate.Match(text);
            if (displayed.Success)
            {
                int month = Array.IndexOf(monthNames, displayed.Groups["month"].Value);
                if (month < 0) return double.NaN;
                int Read(string name) => int.Parse(displayed.Groups[name].Value, CultureInfo.InvariantCulture);
                double time = MakeTime(Read("year"), month, Read("day"), Read("hour"), Read("minute"), Read("second"), 0);
                double offset = Read("offsetHour") * 60 + Read("offsetMinute");
                return TimeClip(time - (displayed.Groups["sign"].Value == "-" ? -offset : offset) * 60000);
            }

            return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AllowWhiteSpaces, out DateTimeOffset parsed)
                ? parsed.ToUnixTimeMilliseconds()
                : double.NaN;
        }

        private static double ParseIso(Match match)
        {
            int Part(string name, int defaultValue) =>
                match.Groups[name].Success ? int.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture) : defaultValue;

            long year = long.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
            if (match.Groups["year"].Value == "-000000") return double.NaN;   // JavaScript rejects negative zero years.
            int month = Part("month", 1), day = Part("day", 1);
            int hour = Part("hour", 0), minute = Part("minute", 0), second = Part("second", 0);
            string fraction = match.Groups["fraction"].Value;
            int milliseconds = fraction.Length == 0 ? 0 : int.Parse(fraction.PadRight(3, '0')[..3], CultureInfo.InvariantCulture);

            int daysInMonth = month is >= 1 and <= 12 ? (int)(DaysFromCivil(month == 12 ? year + 1 : year, month == 12 ? 1 : month + 1, 1) - DaysFromCivil(year, month, 1)) : 0;
            bool valid = month is >= 1 and <= 12 && day >= 1 && day <= daysInMonth
                && minute < 60 && second < 60 && (hour < 24 || (hour == 24 && minute == 0 && second == 0 && milliseconds == 0));
            if (!valid) return double.NaN;

            double time = MakeTime(year, month - 1, day, hour, minute, second, milliseconds);
            string zone = match.Groups["zone"].Value;
            if (zone == "Z") return TimeClip(time);
            if (zone.Length > 0)
            {
                int sign = zone[0] == '-' ? -1 : 1;
                int offsetHour = int.Parse(zone[1..3], CultureInfo.InvariantCulture);
                int offsetMinute = int.Parse(zone[4..6], CultureInfo.InvariantCulture);
                if (offsetHour > 23 || offsetMinute > 59) return double.NaN;
                double offset = sign * (offsetHour * 3600000 + offsetMinute * 60000);
                return TimeClip(time - offset);
            }

            // As in JavaScript: a date on its own is UTC; a date with a time is local.
            return TimeClip(match.Groups["hour"].Success ? FromLocal(time) : time);
        }

        #endregion

        #region Formatting

        private static readonly string[] dayNames = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
        private static readonly string[] monthNames = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };

        /// <summary><c>2026-11-30T04:05:06.007Z</c>; years outside 0-9999 are written <c>+012345</c> or <c>-000001</c>.</summary>
        public static string FormatIso(double time)
        {
            var c = Components(time);
            string year = c.Year is >= 0 and <= 9999
                ? c.Year.ToString("0000", CultureInfo.InvariantCulture)
                : (c.Year < 0 ? "-" : "+") + Math.Abs(c.Year).ToString("000000", CultureInfo.InvariantCulture);
            return $"{year}-{c.Month + 1:00}-{c.Day:00}T{c.Hours:00}:{c.Minutes:00}:{c.Seconds:00}.{c.Milliseconds:000}Z";
        }

        /// <summary><c>Mon Nov 30 2026 15:04:05 GMT+1100 (Australian Eastern Daylight Time)</c>, as JavaScript's toString.</summary>
        public static string FormatLocal(double time) => FormatDate(ToLocal(time)) + " " + FormatTime(time);

        /// <summary><c>Mon Nov 30 2026</c> for a time value already in the frame to show.</summary>
        public static string FormatDate(double frameTime)
        {
            var c = Components(frameTime);
            return $"{dayNames[c.Weekday]} {monthNames[c.Month]} {c.Day:00} {FormatYear(c.Year)}";
        }

        /// <summary><c>15:04:05 GMT+1100 (Australian Eastern Daylight Time)</c>.</summary>
        public static string FormatTime(double time)
        {
            var c = Components(ToLocal(time));
            double offset = LocalOffset(time) / 60000;
            string sign = offset < 0 ? "-" : "+";
            int hours = (int)(Math.Abs(offset) / 60), minutes = (int)(Math.Abs(offset) % 60);
            return $"{c.Hours:00}:{c.Minutes:00}:{c.Seconds:00} GMT{sign}{hours:00}{minutes:00} ({ZoneName(time)})";
        }

        /// <summary><c>Mon, 30 Nov 2026 04:05:06 GMT</c>, as JavaScript's toUTCString.</summary>
        public static string FormatUtc(double time)
        {
            var c = Components(time);
            return $"{dayNames[c.Weekday]}, {c.Day:00} {monthNames[c.Month]} {FormatYear(c.Year)} {c.Hours:00}:{c.Minutes:00}:{c.Seconds:00} GMT";
        }

        /// <summary>Formats with a .NET culture (the current one by default), for toLocaleString and friends.</summary>
        public static string FormatLocale(double time, string format, string? locale)
        {
            CultureInfo culture = locale is null ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(locale);
            double local = ToLocal(time);
            if (!IsInDateTimeRange(local)) return FormatLocal(time);
            DateTime localTime = new DateTime(DateTime.UnixEpoch.Ticks + (long)local * TimeSpan.TicksPerMillisecond, DateTimeKind.Unspecified);
            return localTime.ToString(format, culture);
        }

        private static string FormatYear(long year) =>
            year >= 0 ? year.ToString("0000", CultureInfo.InvariantCulture) : "-" + Math.Abs(year).ToString("0000", CultureInfo.InvariantCulture);

        private static string ZoneName(double time)
        {
            TimeZoneInfo zone = LocalTimeZone;
            bool daylight = IsInDateTimeRange(time) && zone.IsDaylightSavingTime(DateTimeOffset.FromUnixTimeMilliseconds((long)time));
            return daylight ? zone.DaylightName : zone.StandardName;
        }

        #endregion
    }
}

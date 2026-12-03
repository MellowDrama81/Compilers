using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Dates across daylight saving changes, with the time zone set by <see cref="DateValue.UseTimeZone"/> so the tests
    /// don't depend on the machine's zone. Expected values are what JavaScript gives in those zones.
    /// </summary>
    public class TimeZoneTests
    {
        private static TimeZoneInfo Zone(string iana, string windows)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(iana); }
            catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById(windows); }
        }

        private static readonly TimeZoneInfo NewYork = Zone("America/New_York", "Eastern Standard Time");
        private static readonly TimeZoneInfo Sydney = Zone("Australia/Sydney", "AUS Eastern Standard Time");

        private static string Run(TimeZoneInfo zone, string expression)
        {
            using (DateValue.UseTimeZone(zone))
                return Interpreter.Evaluate(expression).ToString() ?? "";
        }

        // New York, 2026: clocks go forward on 8 March at 2:00 (to 3:00) and back on 1 November at 2:00 (to 1:00).
        [Theory]
        [InlineData("Date(2026, 0, 15, 12).getTimezoneOffset()", "300")]
        [InlineData("Date(2026, 6, 15, 12).getTimezoneOffset()", "240")]
        [InlineData("Date(Date.UTC(2026, 2, 8, 6, 59)).getTimezoneOffset()", "300")]   // 1:59 EST, just before
        [InlineData("Date(Date.UTC(2026, 2, 8, 7, 0)).getTimezoneOffset()", "240")]    // 3:00 EDT, just after
        [InlineData("Date(2026, 0, 15, 12).toString()", "Thu Jan 15 2026 12:00:00 GMT-0500 (Eastern Standard Time)")]
        [InlineData("Date(2026, 6, 15, 12).toString()", "Wed Jul 15 2026 12:00:00 GMT-0400 (Eastern Daylight Time)")]
        // 2:30 on 8 March doesn't exist; like JavaScript, it moves forward to 3:30.
        [InlineData("Date(2026, 2, 8, 2, 30).toISOString()", "2026-03-08T07:30:00.000Z")]
        [InlineData("Date(2026, 2, 8, 2, 30).getHours()", "3")]
        [InlineData("Date(\"2026-03-08T02:30\").toISOString()", "2026-03-08T07:30:00.000Z")]
        // 1:30 on 1 November happens twice; like JavaScript, the earlier one (still daylight time) is used.
        [InlineData("Date(2026, 10, 1, 1, 30).toISOString()", "2026-11-01T05:30:00.000Z")]
        [InlineData("Date(\"2026-11-01T01:30\").toISOString()", "2026-11-01T05:30:00.000Z")]
        // Both 1:30s read back as 1:30 local time.
        [InlineData("Date(Date.UTC(2026, 10, 1, 5, 30)).getHours()", "1")]
        [InlineData("Date(Date.UTC(2026, 10, 1, 6, 30)).getHours()", "1")]
        public void NewYork_DaylightSaving(string expression, string expected) => Assert.Equal(expected, Run(NewYork, expression));

        [Theory]
        // Adding a day keeps the local time of day, so the day across a change is 23 or 25 hours long.
        [InlineData("(function() { var d = Date(2026, 2, 7, 12); var t = d.getTime(); d.setDate(d.getDate() + 1); return [d.getHours(), (d.getTime() - t) / 3600000]; })()", "[12, 23]")]
        [InlineData("(function() { var d = Date(2026, 9, 31, 12); var t = d.getTime(); d.setDate(d.getDate() + 1); return [d.getHours(), (d.getTime() - t) / 3600000]; })()", "[12, 25]")]
        // Adding hours counts real time, so it crosses the change.
        [InlineData("(function() { var d = Date(2026, 2, 8, 1, 0); d.setTime(d.getTime() + 3600000); return d.getHours(); })()", "3")]
        public void NewYork_ArithmeticAcrossChanges(string expression, string expected) => Assert.Equal(expected, Run(NewYork, expression));

        // Sydney, 2026: clocks go back on 5 April at 3:00 (to 2:00) and forward on 4 October at 2:00 (to 3:00).
        [Theory]
        [InlineData("Date(2026, 0, 15, 12).getTimezoneOffset()", "-660")]
        [InlineData("Date(2026, 6, 15, 12).getTimezoneOffset()", "-600")]
        [InlineData("Date(2026, 0, 15, 12).toString().substring(0, 33)", "Thu Jan 15 2026 12:00:00 GMT+1100")]
        [InlineData("Date(2026, 6, 15, 12).toString().substring(0, 33)", "Wed Jul 15 2026 12:00:00 GMT+1000")]
        [InlineData("Date(2026, 9, 4, 2, 30).toISOString()", "2026-10-03T16:30:00.000Z")]    // skipped: becomes 3:30
        [InlineData("Date(2026, 3, 5, 2, 30).toISOString()", "2026-04-04T15:30:00.000Z")]    // repeated: the earlier one
        [InlineData("Date(\"2026-07-15\").getHours()", "10")]                                // a date alone is UTC midnight
        public void Sydney_DaylightSaving(string expression, string expected) => Assert.Equal(expected, Run(Sydney, expression));

        [Fact]
        public void UseTimeZoneIsScopedAndNests()
        {
            Assert.Equal(TimeZoneInfo.Local, DateValue.LocalTimeZone);
            using (DateValue.UseTimeZone(NewYork))
            {
                Assert.Equal(NewYork, DateValue.LocalTimeZone);
                using (DateValue.UseTimeZone(Sydney))
                    Assert.Equal(Sydney, DateValue.LocalTimeZone);
                Assert.Equal(NewYork, DateValue.LocalTimeZone);
            }
            Assert.Equal(TimeZoneInfo.Local, DateValue.LocalTimeZone);
        }

        [Fact]
        public void TimeZonesDontLeakBetweenConcurrentScripts()
        {
            // Each flow of execution keeps its own zone, so two hosts' scripts can run in different zones at once.
            string[] results = new string[2];
            Parallel.Invoke(
                () => results[0] = Run(NewYork, "Date(2026, 0, 15, 12).getTimezoneOffset()"),
                () => results[1] = Run(Sydney, "Date(2026, 0, 15, 12).getTimezoneOffset()"));
            Assert.Equal(new[] { "300", "-660" }, results);
        }
    }
}

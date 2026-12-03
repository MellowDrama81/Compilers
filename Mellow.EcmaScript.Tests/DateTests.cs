using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Dates: creating, parsing, reading and changing them, and their formats.</summary>
    public class DateTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            ("Date(0).toISOString()", "1970-01-01T00:00:00.000Z"),
            ("Date(Date.UTC(2026, 10, 30, 4, 5, 6, 7)).toISOString()", "2026-11-30T04:05:06.007Z"),
            ("Date.UTC(2026, 0, 1)", "1767225600000"),
            ("Date.UTC(2026, 12, 1) == Date.UTC(2027, 0, 1)", "true"),
            ("Date.UTC(2026, 1, 29) == Date.UTC(2026, 2, 1)", "true"),
            ("Date.UTC(2024, 1, 29) == Date.UTC(2024, 2, 1)", "false"),
            ("Date(Date.UTC(99, 0)).getUTCFullYear()", "1999"),
            ("Date(-1).toISOString()", "1969-12-31T23:59:59.999Z"),
            ("Date(Date.UTC(-1, 0, 1)).toISOString()", "-000001-01-01T00:00:00.000Z"),
            ("Date(Date.UTC(12345, 0, 1)).toISOString()", "+012345-01-01T00:00:00.000Z"),
            ("Date(Date.UTC(2026, 10, 30)).getUTCDay()", "1"),
            ("Date(0).getUTCDay()", "4"),
            ("Date(0).toUTCString()", "Thu, 01 Jan 1970 00:00:00 GMT"),
            ("Date(Date(123)).getTime()", "123"),
            ("Date(0).valueOf()", "0"),
            ("isNaN(Date(2 ** 62).getTime())", "true"),
            ("Date(\"2026-11-30\").toISOString()", "2026-11-30T00:00:00.000Z"),
            ("Date(\"2026-11\").toISOString()", "2026-11-01T00:00:00.000Z"),
            ("Date(\"2026-11-30T10:20:30Z\").getUTCHours()", "10"),
            ("Date(\"2026-11-30T10:20:30+05:30\").toISOString()", "2026-11-30T04:50:30.000Z"),
            ("Date(\"2026-11-30T10:20:30.5Z\").getUTCMilliseconds()", "500"),
            ("Date.parse(\"2026-11-30T00:00:00Z\")", "1795996800000"),
            ("Date(\"2026-11-30T10:20\").getHours()", "10"),
            ("Date(\"2026-11-30T10:20\").getMinutes()", "20"),
            ("Date(\"Nov 30 2026 10:20\").getHours()", "10"),
            ("Date(\"Nov 30 2026 10:20\").getMonth()", "10"),
            ("isNaN(Date(\"2026-02-30\").getTime())", "true"),
            ("isNaN(Date(\"2026-13-01\").getTime())", "true"),
            ("isNaN(Date.parse(\"nope\"))", "true"),
            ("Date(\"nonsense\").toString()", "Invalid Date"),
            ("Date(\"nonsense\").toISOString()", "ERROR Invalid time value"),
            ("Date(2026, 10, 30).getFullYear()", "2026"),
            ("Date(2026, 10, 30).getMonth()", "10"),
            ("Date(2026, 10, 30).getDate()", "30"),
            ("Date(2026, 10, 30).getDay()", "1"),
            ("Date(2026, 10, 30, 23, 59, 58, 7).getHours()", "23"),
            ("Date(2026, 10, 30, 23, 59, 58, 7).getSeconds()", "58"),
            ("Date(2026, 10, 30, 23, 59, 58, 7).getMilliseconds()", "7"),
            ("Date(2026, 0, 32).getMonth()", "1"),
            ("Date(2026, 0, 32).getDate()", "1"),
            ("Date(2024, 1, 29).getDate()", "29"),
            ("Date(2026, 10, 30).toDateString()", "Mon Nov 30 2026"),
            ("Date(Date.UTC(2026, 10, 30, 4, 5, 6)) - Date(Date.UTC(2026, 10, 30, 4, 5, 0))", "6000"),
            ("Date(1000) < Date(2000)", "true"),
            ("Date(5) == Date(5)", "false"),
            ("Date(5).getTime() == Date(5).getTime()", "true"),
            ("JSON.stringify({when: Date(0)})", "{\"when\":\"1970-01-01T00:00:00.000Z\"}"),
            ("JSON.stringify(Date(\"bad\"))", "null"),
            ("Date(0).toJSON()", "1970-01-01T00:00:00.000Z"),
            ("Date.now() > 1700000000000", "true"),
            ("Date() - Date.now() < 1000", "true"),
            ("Date", "function Date() { [native code] }"),
            ("Date.missing", "undefined"),
            ("Date(0).missing", "undefined"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var d = Date(Date.UTC(2026, 0, 31)); d.setUTCMonth(1); return d.toISOString(); }", "2026-03-03T00:00:00.000Z"),
            ("{ var d = Date(Date.UTC(2026, 10, 30)); d.setUTCDate(d.getUTCDate() + 2); return d.toISOString(); }", "2026-12-02T00:00:00.000Z"),
            ("{ var d = Date(0); d.setUTCHours(25, 30); return d.toISOString(); }", "1970-01-02T01:30:00.000Z"),
            ("{ var d = Date(0); var r = d.setUTCFullYear(2000, 1, 29); return [r == d.getTime(), d.toISOString()]; }", "[true, \"2000-02-29T00:00:00.000Z\"]"),
            ("{ var d = Date(0); d.setUTCMinutes(90); d.setUTCSeconds(-1); return d.toISOString(); }", "1970-01-01T01:29:59.000Z"),
            ("{ var d = Date(0); d.setTime(86400000); return d.getUTCDate(); }", "2"),
            ("{ var d = Date(\"bad\"); d.setUTCFullYear(2001); return d.toISOString(); }", "2001-01-01T00:00:00.000Z"),
            ("{ var d = Date(\"bad\"); return isNaN(d.setUTCHours(1)); }", "true"),
            ("{ var d = Date(2026, 5, 15, 12); d.setHours(8); return [d.getHours(), d.getDate()]; }", "[8, 15]"),
            ("{ var d = Date(2026, 5, 15); d.setDate(0); return [d.getMonth(), d.getDate()]; }", "[4, 31]"),
            ("{ var d = Date(2026, 11, 31); d.setDate(d.getDate() + 1); return [d.getFullYear(), d.getMonth(), d.getDate()]; }", "[2027, 0, 1]"),
            ("{ var d = Date(2026, 0, 15); d.setMonth(1, 3); return [d.getMonth(), d.getDate()]; }", "[1, 3]"),
            ("{ var ds = [Date(3000), Date(1000), Date(2000)]; return ds.sort(function(a, b) { return a - b; }).map(function(d) { return d.getTime(); }); }", "[1000, 2000, 3000]"),
            ("{ return [Date(3), Date(1)].sort((a, b) => a - b).map(function(d) { return d.getTime(); }); }", "[1, 3]"),
            ("{ Date(0).x = 1; }", "ERROR Dates have no settable properties; use the set methods"),
            ("{ var f = Date(0).getTime; f(); }", "ERROR getTime called on something that isn't a date"),
            ("{ var Date = 5; return Date; }", "5"),
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Fact]
        public void LocalDateFormatsMatchHostTimeZone()
        {
            // These depend on the machine's time zone, so the expected values come from .NET's own conversion.
            long time = new DateTimeOffset(2026, 11, 30, 4, 5, 6, TimeSpan.Zero).ToUnixTimeMilliseconds();
            DateTimeOffset local = DateTimeOffset.FromUnixTimeMilliseconds(time).ToLocalTime();
            TimeSpan offset = local.Offset;
            string zoneName = TimeZoneInfo.Local.IsDaylightSavingTime(local) ? TimeZoneInfo.Local.DaylightName : TimeZoneInfo.Local.StandardName;
            string expected = local.ToString("ddd MMM dd yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
                + " GMT" + (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString("hhmm") + " (" + zoneName + ")";

            Context context = new Context();
            context.Add("time", new IntegerValue(time));
            IValue result = Interpreter.Run("{ var d = Date(time); return [d.toString(), d.getTimezoneOffset(), d.getHours(), \"\" + d]; }", context);

            ListValue list = Assert.IsType<ListValue>(result);
            Assert.Equal(new StringValue(expected), list[0]);
            Assert.Equal(new IntegerValue((long)-offset.TotalMinutes), list[1]);
            Assert.Equal(new IntegerValue(local.Hour), list[2]);
            Assert.Equal(new StringValue(expected), list[3]);
        }

        [Fact]
        public void ConvertsDatesToAndFromDotNet()
        {
            Context context = new Context();
            context.Add("offsetDate", ValueWrapper.Wrap(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2))));
            context.Add("utcDate", ValueWrapper.Wrap(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)));
            context.Add("probe", ValueWrapper.Wrap(new DateProbe()));

            IValue result = Interpreter.Run(@"{
                var d = Date(Date.UTC(2026, 0, 2, 3, 4, 5));
                return [offsetDate.toISOString(), utcDate.getUTCHours(), probe.Describe(d), probe.Year(d)];
            }", context);

            Assert.Equal("[\"2026-01-02T01:04:05.000Z\", 3, \"2026-01-02T03:04:05.0000000Z\", 2026]", result.ToString());
        }

        private class DateProbe
        {
            public string Describe(DateTime date) => date.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            public int Year(DateTimeOffset date) => date.Year;
        }

        [Fact]
        public void FormatsWithACulture()
        {
            // The toLocale... methods use a .NET culture: one named in the call, or the host's current one.
            // (Newer ICU versions put a narrow no-break space before AM/PM, so spaces are normalised.)
            string Format(string expression)
            {
                using (DateValue.UseTimeZone(TimeZoneInfo.Utc))
                    return (Interpreter.Evaluate(expression).ToString() ?? "").Replace('\u202F', ' ');
            }

            Assert.Equal("1/2/2026", Format("Date(Date.UTC(2026, 0, 2, 3, 4, 5)).toLocaleDateString(\"en-US\")"));
            Assert.Equal("3:04:05 AM", Format("Date(Date.UTC(2026, 0, 2, 3, 4, 5)).toLocaleTimeString(\"en-US\")"));
            Assert.Equal("1/2/2026 3:04:05 AM", Format("Date(Date.UTC(2026, 0, 2, 3, 4, 5)).toLocaleString(\"en-US\")"));
            Assert.Equal("Invalid Date", Format("Date(\"bad\").toLocaleString()"));

            System.Globalization.CultureInfo original = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.Equal("02.01.2026", Format("Date(Date.UTC(2026, 0, 2)).toLocaleDateString()"));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = original;
            }
        }
    }
}

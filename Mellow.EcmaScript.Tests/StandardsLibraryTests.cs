using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsLibraryTests
{
    [Fact]
    public void NumericCollationComparesSupplementaryDigitsBeforeCase()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const compare = new Intl.Collator('en', { numeric: true, caseFirst: 'upper' }).compare;
            const two = String.fromCodePoint(0x1d7d0);
            const ten = String.fromCodePoint(0x1d7cf, 0x1d7ce);
            compare(two, ten) < 0 && compare('a10', 'A2') > 0 && compare('a02', 'A2') > 0;
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void SharedBufferUpdatesSurviveGrowthAndOverlappingAccesses()
    {
        SharedBufferMemory memory = new(8);
        const int updates = 4000;
        Parallel.Invoke(
            () =>
            {
                for (int index = 0; index < updates; index++)
                    memory.UpdateBits(0, 4, value => value + 1);
            },
            () =>
            {
                for (int index = 0; index < updates; index++)
                    memory.UpdateBits(4, 4, value => value + 1);
            },
            () =>
            {
                for (int length = 4096; length <= 65536; length += 4096)
                    memory.Grow(length);
            });
        Assert.Equal((ulong)updates << 32 | updates, memory.ReadBits(0, 8));
        Assert.Equal(65536, memory.ByteLength);
        Assert.Equal(0ul, memory.ReadBits(memory.ByteLength - 8, 8));
    }

    [Fact]
    public void RegExpFoldsEachCodePointBeforeComparingClassStrings()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            /^[\q{Ab}&&\q{aB}]$/iv.test('AB') &&
            !/^[\q{Ab}--\q{aB}]$/iv.test('ab') &&
            /^[\q{𐐀K}]$/iv.test('𐐨K') &&
            !/^[\q{\u{D800}\u{DC00}}]$/iv.test('𐀀') &&
            /^[\q{\u{D800}k}]$/iv.test('\uD800K');
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void JsonReviverReceivesOriginalLoneSurrogateSource()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const original = '"' + String.fromCharCode(0xd800) + '"';
            let source;
            const value = JSON.parse(original, (_, parsed, context) => {
                source = context.source;
                return parsed;
            });
            value.charCodeAt(0) === 0xd800 && source === original &&
                JSON.stringify(value) === '"\\ud800"';
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void WeakReferenceKeepsTargetUntilJobBoundary()
    {
        EcmaScriptRuntime runtime = new();
        NativeFunction forceCollection = new("forceCollection", (_, _) =>
        {
            GC.Collect();
            return UndefinedValue.Instance;
        });
        runtime.GlobalObject.DefineOwn(new StringValue("forceCollection"), forceCollection);
        IValue kept = runtime.Execute("""
            var reference = new WeakRef({});
            var held;
            var registry = new FinalizationRegistry(value => held = value);
            registry.register(reference.deref(), 42);
            forceCollection();
            reference.deref() !== undefined;
            """);
        Assert.Equal(BooleanValue.True, kept);

        GC.Collect();
        runtime.Execute("void 0;");
        IValue collected = runtime.Execute("reference.deref() === undefined && held === 42;");
        Assert.Equal(BooleanValue.True, collected);
    }

    [Fact]
    public void DateTimeFormatUsesPrimaryIdentifiersAndIanaTransitions()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const aliases = new Intl.DateTimeFormat('en', { timeZone: 'etc/gmt' }).resolvedOptions().timeZone === 'UTC' &&
                new Intl.DateTimeFormat('en', { timeZone: 'Asia/Calcutta' }).resolvedOptions().timeZone === 'Asia/Kolkata' &&
                new Intl.DateTimeFormat('en', { timeZone: 'Pacific/Truk' }).resolvedOptions().timeZone === 'Pacific/Chuuk';
            const troll = new Intl.DateTimeFormat('en', { timeZone: 'Antarctica/Troll', hour: 'numeric', hourCycle: 'h23' });
            function hour(month) {
                return +troll.formatToParts(Date.UTC(2040, month, 1)).find(part => part.type === 'hour').value;
            }
            aliases && hour(0) === 0 && hour(6) === 2;
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void DateTimeFormatConvertsExtendedYearsAndIslamicTabularEpochs()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            function fields(calendar, date) {
                const formatter = new Intl.DateTimeFormat('en', {
                    calendar, timeZone: 'UTC', numberingSystem: 'latn',
                    year: 'numeric', month: 'numeric', day: 'numeric'
                });
                return formatter.formatToParts(new Date(date)).filter(part => part.type !== 'literal')
                    .reduce((fields, part) => { fields[part.type] = +part.value; return fields; }, {});
            }
            const civil = fields('islamic-civil', '0622-07-19');
            const tabular = fields('islamic-tbla', '0622-07-18');
            fields('gregory', '0000-01-01').year === 1 &&
                fields('buddhist', '+010000-01-01').year === 10543 &&
                fields('roc', '1910-01-01').year === 2 &&
                fields('roc', '+010000-01-01').year === 8089 &&
                civil.year === 1 && civil.month === 1 && civil.day === 1 &&
                tabular.year === 1 && tabular.month === 1 && tabular.day === 1;
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void DateTimeFormatNamesLunarMonthsInTheRequestedCalendarAndLocale()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            function month(locale, calendar, date) {
                const formatter = new Intl.DateTimeFormat(locale, {
                    calendar, timeZone: 'UTC', month: 'long', day: 'numeric'
                });
                return formatter.formatToParts(new Date(date)).find(part => part.type === 'month').value;
            }
            month('en', 'hebrew', '2023-03-01') === 'Adar' &&
                month('en', 'hebrew', '2024-03-20') === 'Adar II' &&
                month('en', 'hebrew', '+010000-01-01') === 'Heshvan' &&
                month('en', 'chinese', '2023-03-24').endsWith('bis') &&
                month('ko', 'dangi', '2023-03-24').startsWith('윤');
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void JapaneseDateTimeFormatUsesTheEraInEffectOnTheLocalDate()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const japanese = new Intl.DateTimeFormat('en', {
                calendar: 'japanese', timeZone: '+09:00', year: 'numeric', era: 'short'
            });
            function fields(date) {
                return japanese.formatToParts(new Date(date)).reduce((fields, part) => {
                    fields[part.type] = part.value;
                    return fields;
                }, {});
            }
            const lastHeisei = fields('2019-04-30T14:59:59Z');
            const firstReiwa = fields('2019-04-30T15:00:00Z');
            const future = fields('+010000-01-01');
            lastHeisei.year === '31' && lastHeisei.era === 'Heisei' &&
                firstReiwa.year === '1' && firstReiwa.era === 'Reiwa' &&
                future.year === '7982' && future.era === 'Reiwa';
            """);
        Assert.Equal(BooleanValue.True, result);
    }

    [Fact]
    public void EastAsianCalendarExtendsTheLunarCalendarBeyondPlatformTables()
    {
        static (long Year, int Month, int Day, bool LeapMonth) Date(int year, int month, int day) =>
            EastAsianCalendar.GetDate(DateValue.DaysFromCivil(year, month, day) * DateValue.MsPerDay, year, false);

        Assert.Equal((2101L, 1, 1, false), Date(2101, 1, 29));
        Assert.Equal((2101L, 4, 4, false), Date(2101, 5, 1));
        Assert.Equal((1850L, 11, 10, false), Date(1850, 12, 13));
        foreach (double time in new[] { -8.64e15, 8.64e15 })
        {
            var date = EastAsianCalendar.GetDate(time, DateValue.Components(time).Year, false);
            Assert.InRange(date.Month, 1, 12);
            Assert.InRange(date.Day, 1, 30);
        }
    }
}

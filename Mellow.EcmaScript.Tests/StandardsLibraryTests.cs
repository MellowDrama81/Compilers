using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests;

public class StandardsLibraryTests
{
    [Fact]
    public void PaddingFollowsStringPadAndRejectsOversizedResults()
    {
        // Lengths are ToLength conversions, so 2 ** 31 no longer wraps to a negative int and returns the text unchanged.
        // The fill string is converted only when padding is needed. V8 and SpiderMonkey agree.
        Assert.Equal(new StringValue("1212121abc abcxyxyx   a|a   |ab|x len RangeError RangeError RangeError RangeError"),
            new EcmaScriptRuntime().Execute("""
            const seen = [];
            "abc".padStart({ valueOf() { seen.push("len"); return 2; } }, { toString() { seen.push("fill"); return "-"; } });
            const errors = [() => "x".padStart(2 ** 30), () => "x".padEnd(2 ** 31), () => "x".padStart(2 ** 53),
                () => "ab".repeat(2 ** 29)].map(f => { try { f(); return "none"; } catch (error) { return error.name; } });
            ["abc".padStart(10, "12"), "abc".padEnd(8, "xy"), "a".padStart(3) + "|" + "a".padEnd(4, undefined) + "|" +
                "ab".padStart(-1, "x") + "|" + "x".padStart(5, ""), seen.join(), ...errors].join(" ");
            """));
    }

    [Fact]
    public void StringBuildersStopAtTheLongestDotNetString()
    {
        // Concatenation, templates, join, JSON.stringify and String.raw check their results against this limit. A longer
        // result throws a RangeError instead of an OutOfMemoryException that would escape to the host.
        Assert.Equal(0x3FFFFFDF, Mellow.EcmaScript.Operators.Operations.MaxStringLength);
        Mellow.EcmaScript.Operators.Operations.RequireStringLength(Mellow.EcmaScript.Operators.Operations.MaxStringLength);
        ScriptException error = Assert.Throws<ScriptException>(() =>
            Mellow.EcmaScript.Operators.Operations.RequireStringLength(Mellow.EcmaScript.Operators.Operations.MaxStringLength + 1L));
        Assert.Equal("RangeError", ((ErrorValue)error.Value).Name);
    }

    [Fact]
    public void ArrayNumericCoercionUsesObservableDateConversions()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const length = new Date(0);
            length.valueOf = () => 2;
            const arrayLike = {0: 'a', 1: 'b', length};
            const lengthCoercion = Array.from(arrayLike).join('') === 'ab' &&
                Array.prototype.at.call(arrayLike, 1) === 'b';
            const count = new Date(0);
            count.valueOf = () => 1;
            const mutable = [1, 2, 3];
            const deleteCoercion = mutable.splice(1, count).join(',') === '2' && mutable.join(',') === '1,3';
            const compare = (a, b) => {
                const result = new Date(0);
                result.valueOf = () => a - b;
                return result;
            };
            const sortCoercion = [2, 1].sort(compare).join(',') === '1,2' &&
                [2, 1].toSorted(compare).join(',') === '1,2' &&
                new Uint8Array([2, 1]).sort(compare).join(',') === '1,2' &&
                new Uint8Array([2, 1]).toSorted(compare).join(',') === '1,2';
            const marker = {};
            length.valueOf = () => { throw marker; };
            let error;
            try { Array.from(arrayLike); } catch (caught) { error = caught; }
            lengthCoercion && deleteCoercion && sortCoercion && error === marker;
            """));
    }

    [Fact]
    public void NumberFormatClassifiesStringOverflowAndSignedUnderflowWithoutLosingFinitePrecision()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const format = new Intl.NumberFormat('en', { notation: 'scientific', maximumSignificantDigits: 21 });
            const hasPart = (value, type) => format.formatToParts(value).some(part => part.type === type);
            const overflowHex = '0x1' + '0'.repeat(256);
            const finiteHex = '0x8' + '0'.repeat(255);
            const decimal = new Intl.NumberFormat('en', { useGrouping: false });
            hasPart('1.7976931348623159e308', 'infinity') &&
                !hasPart('1.7976931348623158e308', 'infinity') &&
                hasPart('-2e308', 'infinity') && hasPart('-2e308', 'minusSign') &&
                format.format('2.4703282292062327e-324') === format.format(0) &&
                format.format('-2.4703282292062327e-324') === format.format(-0) &&
                format.format('2.4703282292062328e-324') !== format.format(0) &&
                hasPart(overflowHex, 'infinity') && !hasPart(finiteHex, 'infinity') &&
                !hasPart(BigInt(overflowHex), 'infinity') &&
                decimal.format('9007199254740993') === '9007199254740993';
            """));
    }

    [Fact]
    public void PluralRangeUsesEqualFormattedDigitsBeforeApplyingRangeRules()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const rules = new Intl.PluralRules('en', { maximumFractionDigits: 0 });
            rules.selectRange(-1, 1) === 'one' &&
                rules.selectRange(-1.2, 0.7) === 'one' &&
                rules.selectRange(1, 2) === 'other';
            """));
    }

    [Fact]
    public void NumberFormatRejectsNonDigitsInStringExponents()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            const format = new Intl.NumberFormat('en', { useGrouping: false });
            ['1e2\u0000', '0e+\u0000', '1e\u0662', '1e-'].every(
                value => format.formatToParts(value)[0].type === 'nan') &&
                format.format('1e+2') === '100';
            """));
    }

    [Fact]
    public void ExponentiationAndMathPowUseNumberExponentiateSpecialCases()
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute("""
            Number.isNaN(1 ** NaN) && Number.isNaN(Math.pow(1, NaN)) &&
                Number.isNaN((-1) ** Infinity) && NaN ** 0 === 1 &&
                Object.is((-0) ** 3, -0);
            """));
    }

    [Theory]
    [InlineData("formatRange")]
    [InlineData("formatRangeToParts")]
    public void DateTimeFormatRangeCoercesBothEndpointsBeforeClipping(string method)
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute($$"""
            const formatter = new Intl.DateTimeFormat('en', { timeZone: 'UTC' });
            const marker = {};
            let order = '';
            const start = { valueOf() { order += 'start'; return NaN; } };
            const end = { valueOf() { order += 'end'; throw marker; } };
            let caught;
            try { formatter.{{method}}(start, end); } catch (error) { caught = error; }
            caught === marker && order === 'startend';
            """));
    }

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

    [Theory]
    [InlineData("""/(s)\1/iu.test('s\u017F')""")]
    [InlineData("""/(\u03C3)\1/iu.test('\u03C3\u03C2')""")]
    [InlineData("""/(\u{10400})\1/iu.test('\u{10400}\u{10428}')""")]
    [InlineData("""!/(s)\1/i.test('s\u017F')""")]
    [InlineData("""!/(\u1F80)\1/i.test('\u1F80\u1F88') && /(\u1F80)\1/iu.test('\u1F80\u1F88')""")]
    [InlineData("""/([a-z]+)\1/iu.test('asA\u017F')""")]
    [InlineData("""/^(?:(s)|(k))+\1\2$/iu.test('ks\u017F')""")]
    [InlineData("""/^(?:(?<a>s)|(?<a>k))\k<a>$/iu.test('k\u212A')""")]
    [InlineData("""/(?<=\1(s))$/iu.test('\u017Fs')""")]
    [InlineData("""/^(?!(s)\1x)(s)\1\2$/iu.test('s\u017F')""")]
    [InlineData("""/^([\q{ss|s}])\1\u017F$/iv.test('ss\u017F')""")]
    [InlineData("""'x\u017Fs'.replaceAll(/(s)\1/giu, '$1') === 'x\u017F'""")]
    [InlineData("""/^(s)(?i:\1)(?-i:\1)$/u.test('s\u017Fs')""")]
    [InlineData("""!/^(s)(?i:\1)(?-i:\1)$/u.test('s\u017FS')""")]
    [InlineData("""
        const match = /(?<letter>\u{10400})\k<letter>/div.exec('x\u{10400}\u{10428}');
        match.index === 1 && match.groups.letter === '\u{10400}' &&
            match[0] === '\u{10400}\u{10428}' &&
            match.indices.groups.letter[0] === 1 && match.indices.groups.letter[1] === 3
        """)]
    public void RegExpBackreferencesUseEcmaScriptCaseEquivalence(string script)
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute(script));
    }

    [Theory]
    [InlineData("""/foo(.+)bar\1/u.exec('foo\uD834bar\uD834\uDC00') === null""")]
    [InlineData("""/foo(.+)bar\1/v.exec('foo\uD834bar\uD834\uDC00') === null""")]
    [InlineData("""/(?<=\1(.))$/u.exec('\uD834\uDC00\uDC00') === null""")]
    [InlineData("""/(?<=\1(.))$/u.exec('\uDC00\uDC00')[1] === '\uDC00'""")]
    public void RegExpUnicodeBackreferencesMatchWholeCodePoints(string script)
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute(script));
    }

    // The differential RegExp audit found these where the tested V8 build departs from the specification and
    // SpiderMonkey follows it. Duplicate group names are allowed only in different alternatives, so a group nested in
    // another of the same name is an early error, even in the outer group's first alternative, which V8 accepts.
    // Without the u flag, Canonicalize maps s to S, so the lazy group repeats zero times and the match is at index 4,
    // where V8 finds none. A modifier applies only inside its group, where V8 also ignores case after it. With the u
    // flag a global search never starts inside a surrogate pair, where V8 finds an empty match.
    [Theory]
    [InlineData("""(() => { try { new RegExp('(?<x>(?<x>a)|b)'); } catch (e) { return e instanceof SyntaxError; } })()""")]
    [InlineData("""(() => { try { new RegExp('(?<x>(?<x>a)b|c)', 'u'); } catch (e) { return e instanceof SyntaxError; } })()""")]
    [InlineData("""new RegExp('(?<x>a)|(?<x>b)').exec('b').groups.x === 'b'""")]
    [InlineData("""/((?-i:\uD83D.)(?:\B(s$.)[\s\S])*[^a]+)*?s/i.exec('\u00DF\u017FA\uD83DS ').index === 4""")]
    [InlineData("""/(?i:x)|KS?/.exec('Ks')[0] === 'K'""")]
    [InlineData("""[...'_\u{1F600}a'.matchAll(/(?!(\1*[a-z]))\B/gu)].length === 0""")]
    public void RegExpFollowsTheSpecificationWhereReferenceEnginesDisagree(string script)
    {
        Assert.Equal(BooleanValue.True, new EcmaScriptRuntime().Execute(script));
    }

    [Fact]
    public void RegExpLastIndexUsesObservableNumberCoercion()
    {
        IValue result = new EcmaScriptRuntime().Execute("""
            const index = new Date(0);
            index.valueOf = () => 1;
            const global = /a/g;
            global.lastIndex = index;
            const position = global.exec('aa').index;

            const ordinary = /a/;
            ordinary.lastIndex = index;
            index.valueOf = () => { throw 23; };
            let caught;
            try { ordinary.test('a'); } catch (error) { caught = error; }
            position === 1 && global.lastIndex === 2 &&
                caught === 23 && ordinary.lastIndex === index;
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
    public void FinalizationCleanupReportsAfterOtherReadyJobsRun()
    {
        EcmaScriptRuntime runtime = new();
        runtime.GlobalObject.DefineOwn(new StringValue("forceCollection"), new NativeFunction("forceCollection", (_, _) =>
        {
            GC.Collect();
            return UndefinedValue.Instance;
        }));
        runtime.Execute("""
            var events = [];
            var failure = {};
            var first = new FinalizationRegistry(value => {
                events.push(value);
                if (value === 'first') {
                    Promise.resolve().then(() => events.push('promise'));
                    throw failure;
                }
            });
            var second = new FinalizationRegistry(value => events.push(value));
            var firstTarget = {}, secondTarget = {};
            first.register(firstTarget, 'first');
            first.register(firstTarget, 'later');
            second.register(secondTarget, 'second');
            """);

        ScriptException failure = Assert.Throws<ScriptException>(() =>
            runtime.Execute("firstTarget = secondTarget = undefined; forceCollection();"));
        Assert.Same(runtime.GlobalObject[new StringValue("failure")], failure.Value);
        ListValue events = Assert.IsType<ListValue>(runtime.GlobalObject[new StringValue("events")]);
        Assert.Equal(["first", "second", "promise"], events.Items.Select(value => Assert.IsType<StringValue>(value).Value));
        runtime.RunPendingJobs();
        Assert.Equal(["first", "second", "promise", "later"], events.Items.Select(value => Assert.IsType<StringValue>(value).Value));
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

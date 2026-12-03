using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// The URI functions, <c>structuredClone</c>, <c>WeakRef</c>, <c>FinalizationRegistry</c>, well-formed strings and
    /// <c>Intl</c>.
    /// </summary>
    public class WebBuiltinTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // URI functions
            ("""{ return encodeURIComponent("a b&c/é😀"); }""", "a%20b%26c%2F%C3%A9%F0%9F%98%80"),
            ("""{ return encodeURIComponent("-_.!~*'()"); }""", "-_.!~*'()"),
            ("""{ return encodeURI("http://x.com/a b?q=1&r=é#top"); }""", "http://x.com/a%20b?q=1&r=%C3%A9#top"),
            ("""{ return [decodeURIComponent("%E2%82%AC%20x%2F"), decodeURI("%E2%82%AC%20x%2F%3F")]; }""", "[\"€ x/\", \"€ x%2F%3F\"]"),
            ("""{ return decodeURIComponent(encodeURIComponent("ünï 😀 ✓")); }""", "ünï 😀 ✓"),
            ("""{ return encodeURIComponent(42); }""", "42"),
            ("""{ try { decodeURIComponent("%E0%A4%A"); } catch (e) { return [e.name, e.message, e instanceof URIError]; } }""", "[\"URIError\", \"URI malformed\", true]"),
            ("""{ try { decodeURIComponent("%C3%28"); } catch (e) { return e.name; } }""", "URIError"),
            ("""{ try { decodeURIComponent("%"); } catch (e) { return e.name; } }""", "URIError"),
            ("""{ try { encodeURIComponent("\uD800"); } catch (e) { return e.name; } }""", "URIError"),

            // structuredClone
            ("""{ const o = { a: [1, { b: 2 }], d: new Date(0), m: new Map([[1, 2]]), s: new Set([3]) }; o.self = o; const c = structuredClone(o); return [c !== o, c.self === c, c.a[1].b, c.d.getTime(), c.d !== o.d, c.m.get(1), [...c.s], c.a !== o.a]; }""",
                "[true, true, 2, 0, true, 2, [3], true]"),
            ("""{ const shared = { x: 1 }; const c = structuredClone([shared, shared]); return c[0] === c[1]; }""", "true"),
            ("""{ class P { constructor() { this.x = 1; } get y() { return 2; } } const c = structuredClone(new P()); return [c.x, c.y, c instanceof P]; }""", "[1, undefined, false]"),
            ("""{ const e = structuredClone(new RangeError("r")); return [e.name, e.message, e instanceof RangeError]; }""", "[\"RangeError\", \"r\", true]"),
            ("""{ const r = structuredClone(/a+/gi); return [r.source, r.flags]; }""", "[\"a+\", \"gi\"]"),
            ("""{ const a = new Uint16Array([1, 2]); const c = structuredClone(a); c[0] = 9; return [a[0], c]; }""", "[1, Uint16Array(2) [9, 2]]"),
            ("""{ return [structuredClone(5), structuredClone("s"), structuredClone(null), structuredClone(10n)]; }""", "[5, \"s\", null, 10n]"),
            ("""{ try { structuredClone({ f() {} }); } catch (e) { return e.name; } }""", "DataCloneError"),
            ("""{ try { structuredClone(Symbol("s")); } catch (e) { return e.name; } }""", "DataCloneError"),

            // WeakRef and FinalizationRegistry
            ("""{ const target = { x: 1 }; const r = new WeakRef(target); return [r.deref() === target, r instanceof WeakRef, String(r)]; }""", "[true, true, \"[object WeakRef]\"]"),
            ("""{ try { new WeakRef(1); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ const f = new FinalizationRegistry(held => {}); const token = {}; f.register({}, "held", token); return [f.unregister(token), f.unregister(token), String(f)]; }""", "[true, false, \"[object FinalizationRegistry]\"]"),
            ("""{ const f = new FinalizationRegistry(() => {}); const o = {}; try { f.register(o, o); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ try { new FinalizationRegistry(5); } catch (e) { return "error"; } }""", "error"),

            // Well-formed strings
            ("""{ return ["ab\uD800".isWellFormed(), "ab😀".isWellFormed(), "a\uDC00b".toWellFormed().charCodeAt(1), "ok".toWellFormed()]; }""", "[false, true, 65533, \"ok\"]"),

            // Intl.NumberFormat
            ("""{ return [new Intl.NumberFormat().format(1234567.891), new Intl.NumberFormat("de-DE").format(1234567.891), new Intl.NumberFormat("en-US").format(-0.5)]; }""", "[\"1,234,567.891\", \"1.234.567,891\", \"-0.5\"]"),
            ("""{ return [(1234.5).toLocaleString(), (0.256).toLocaleString("en-US", { style: "percent" }), (1234.5678).toLocaleString("en-US", { maximumFractionDigits: 2 })]; }""", "[\"1,234.5\", \"26%\", \"1,234.57\"]"),
            ("""{ return [new Intl.NumberFormat("en-US", { style: "currency", currency: "USD" }).format(-1234.5), new Intl.NumberFormat("en-US", { style: "currency", currency: "EUR" }).format(3)]; }""", "[\"-$1,234.50\", \"€3.00\"]"),
            ("""{ const f = o => new Intl.NumberFormat("en", o).format; return [f({ minimumFractionDigits: 2 })(1), f({ maximumFractionDigits: 0 })(2.5), f({ useGrouping: false })(12345), f({ minimumIntegerDigits: 3 })(7)]; }""", "[\"1.00\", \"3\", \"12345\", \"007\"]"),
            ("""{ return [new Intl.NumberFormat().format(NaN), new Intl.NumberFormat().format(-Infinity), new Intl.NumberFormat().format(12345678901234567890n)]; }""", "[\"NaN\", \"-∞\", \"12,345,678,901,234,567,890\"]"),
            ("""{ const o = new Intl.NumberFormat("en-US", { style: "percent" }).resolvedOptions(); return [o.locale, o.style, o.minimumFractionDigits, o.maximumFractionDigits, o.useGrouping]; }""", "[\"en-US\", \"percent\", 0, 0, true]"),
            ("""{ try { new Intl.NumberFormat("en", { style: "currency" }); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ try { new Intl.NumberFormat("en", { maximumFractionDigits: 101 }); } catch (e) { return e.name; } }""", "RangeError"),
            ("""{ try { new Intl.NumberFormat("not a locale!"); } catch (e) { return e.name; } }""", "RangeError"),

            // Intl.DateTimeFormat
            ("""{ const d = new Date(Date.UTC(2024, 0, 2, 15, 4, 5)); const f = o => new Intl.DateTimeFormat("en-US", Object.assign({ timeZone: "UTC" }, o)).format(d); return [f({}), f({ dateStyle: "full" }), f({ dateStyle: "long" }), f({ dateStyle: "medium" }), f({ dateStyle: "short" })]; }""",
                "[\"1/2/2024\", \"Tuesday, January 2, 2024\", \"January 2, 2024\", \"Jan 2, 2024\", \"1/2/24\"]"),
            ("""{ const d = new Date(Date.UTC(2024, 0, 2, 15, 4, 5)); const f = o => new Intl.DateTimeFormat("en-US", Object.assign({ timeZone: "UTC" }, o)).format(d); return [f({ year: "numeric", month: "long" }), f({ hour: "2-digit", minute: "2-digit", hour12: false }), f({ weekday: "short" }), f({ month: "2-digit", day: "2-digit" })]; }""",
                "[\"January 2024\", \"15:04\", \"Tue\", \"01/02\"]"),
            ("""{ const d = new Date(Date.UTC(2024, 0, 2, 15, 4, 5)); const f = (l, o) => new Intl.DateTimeFormat(l, Object.assign({ timeZone: "UTC" }, o)).format(d); return [f("de-DE", {}), f("de-DE", { dateStyle: "long" })]; }""",
                "[\"2.1.2024\", \"2. Januar 2024\"]"),
            ("""{ const d = Date.UTC(2024, 6, 1, 12); return new Intl.DateTimeFormat("en-US", { timeZone: "Asia/Tokyo", hour: "2-digit", hour12: false, minute: "2-digit" }).format(d); }""", "21:00"),
            ("""{ try { new Intl.DateTimeFormat("en", { dateStyle: "long", year: "numeric" }); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ try { new Intl.DateTimeFormat("en", { timeZone: "Nowhere/Special" }); } catch (e) { return e.name; } }""", "RangeError"),
            ("""{ try { new Intl.DateTimeFormat().format(NaN); } catch (e) { return e.name; } }""", "RangeError"),

            // Intl.Collator and localeCompare
            ("""{ const c = new Intl.Collator("en", { numeric: true }); return ["a10", "a2", "a1"].sort(c.compare); }""", "[\"a1\", \"a2\", \"a10\"]"),
            ("""{ return [new Intl.Collator("en", { sensitivity: "base" }).compare("a", "Á"), new Intl.Collator("en", { sensitivity: "accent" }).compare("a", "á"), new Intl.Collator("en").compare("a", "A")]; }""", "[0, -1, -1]"),
            ("""{ return ["a".localeCompare("b"), "résumé".localeCompare("resume", "en", { sensitivity: "base" }), "2".localeCompare("10", undefined, { numeric: true })]; }""", "[-1, 0, -1]"),
            ("""{ return [Object.prototype.toString.call(new Intl.Collator()), new Intl.Collator() instanceof Intl.Collator, new Intl.Collator() instanceof Intl.NumberFormat]; }""", "[\"[object Intl.Collator]\", true, false]"),
            ("""{ return [Intl.getCanonicalLocales("EN-us"), Intl.NumberFormat.supportedLocalesOf(["fr-FR", "de"]), Object.prototype.toString.call(Intl)]; }""", "[[\"en-US\"], [\"fr-FR\", \"de\"], \"[object Intl]\"]"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

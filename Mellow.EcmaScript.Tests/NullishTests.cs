using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Nullish coalescing (<c>??</c>, <c>??=</c>) and optional chaining (<c>?.</c>), and reading properties of null.</summary>
    public class NullishTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            // ?? replaces only null and undefined; other falsy values are kept, unlike ||.
            ("null ?? 5", "5"), ("undefined ?? 5", "5"), ("0 ?? 5", "0"), ("\"\" ?? 5", ""), ("false ?? 5", "false"),
            ("NaN ?? 5", "NaN"), ("[] ?? 5", "[]"), ("[0 || 5, 0 ?? 5]", "[5, 0]"),
            ("null ?? undefined ?? 3", "3"), ("null ?? undefined", "undefined"), ("1 ?? null ?? 3", "1"),
            // Operands are at the level of |, so arithmetic, comparison and bitwise operators bind tighter.
            ("1 | 2 ?? 9", "3"), ("null ?? 1 + 2", "3"), ("null ?? 1 < 2", "true"), ("null ?? 1 ? \"y\" : \"n\"", "y"),
            // Mixing with && or || needs brackets.
            ("(null || 0) ?? 7", "0"), ("(null && 1) ?? 7", "7"), ("null ?? (0 || 7)", "7"), ("(null ?? 0) || 7", "7"),
            // Optional chaining
            ("null?.a", "undefined"), ("undefined?.a", "undefined"), ("null?.[0]", "undefined"), ("null?.()", "undefined"),
            ("\"abc\"?.length", "3"), ("[1, 2]?.[1]", "2"), ("{a: {b: 1}}?.a?.b", "1"), ("{a: 1}?.b?.c", "undefined"),
            ("{a: 0}?.a", "0"), ("{a: false}?.a ?? true", "false"), ("Math?.max(1, 2)", "2"), ("Math.missing?.(1)", "undefined"),
            // A ? followed by a number is still the conditional operator.
            ("true?.5:2", "0.5"), ("false ?.5 : 2", "2"), ("null ?.5 : 2", "2"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            // ?? only evaluates its right side when it's needed.
            ("{ var calls = 0; var f = function() { calls += 1; return 9; }; return [1 ?? f(), null ?? f(), calls]; }", "[1, 9, 1]"),
            ("{ var greet = function(name) { return \"hello \" + (name ?? \"world\"); }; return [greet(), greet(\"\"), greet(null)]; }", "[\"hello world\", \"hello \", \"hello world\"]"),
            ("{ var options = {retries: 0}; return [options.retries ?? 3, options.timeout ?? 30]; }", "[0, 30]"),
            // ??=
            ("{ var a = null; var b = 0; var c; a ??= 4; b ??= 4; c ??= 4; return [a, b, c]; }", "[4, 0, 4]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = 1; a ??= f(); var b = null; b ??= f(); return [a, b, calls]; }", "[1, 5, 1]"),
            ("{ var o = {}; o.list ??= []; o.list.push(1); o.list ??= [9]; return o; }", "{list: [1]}"),
            ("{ var o = {}; o[\"k\"] ??= 1; o[\"k\"] ??= 2; return o.k; }", "1"),
            ("{ var a = false; return [a ??= true, a]; }", "[false, false]"),
            // ?. reads the rest of the chain only when the value isn't null or undefined.
            ("{ var o = {a: {b: {c: 1}}}; return [o?.a?.b?.c, o.a?.b.c, o?.[\"a\"]?.b.c]; }", "[1, 1, 1]"),
            ("{ var o = {a: null}; return [o.a?.b, o.x?.y, o.a?.b.c.d]; }", "[undefined, undefined, undefined]"),
            ("{ var o = null; return [o?.a, o?.[1], o?.f(), o?.a.b.c(), o?.a[0].b]; }", "[undefined, undefined, undefined, undefined, undefined]"),
            ("{ var a = [1, [2, 3]]; return [a?.[1]?.[0], a?.length, a?.[5]?.[0], a[5]?.x]; }", "[2, 2, undefined, undefined]"),
            // The skipped part of the chain isn't evaluated: neither keys nor arguments.
            ("{ var calls = 0; var o = null; o?.[calls += 1]; o?.f(calls += 1); o?.a[calls += 1]; return calls; }", "0"),
            ("{ var calls = 0; var o = {}; o.f?.(calls += 1); return calls; }", "0"),
            ("{ var calls = 0; var o = {a: []}; o?.[\"a\"][calls += 1]; return calls; }", "1"),
            // Optional calls keep this.
            ("{ var o = {f: function() { return this.v; }, v: 7}; return [o.f?.(), o?.f(), o?.[\"f\"](), o[\"f\"](), o.g?.()]; }", "[7, 7, 7, 7, undefined]"),
            ("{ var o = {inner: {f: function() { return this.v; }, v: 8}}; return [o?.inner.f(), o.inner?.f?.()]; }", "[8, 8]"),
            ("{ var f = null; return f?.(1); }", "undefined"),
            ("{ var f = function(x) { return x * 2; }; return f?.(4); }", "8"),
            ("{ var user = {profile: null}; return user.profile?.name ?? \"anonymous\"; }", "anonymous"),
            ("{ var user = {profile: {name: \"Ann\"}}; return user.profile?.name ?? \"anonymous\"; }", "Ann"),
            ("{ var m = null; return m?.get(\"a\") ?? \"none\"; }", "none"),
            ("{ var m = Map([[\"a\", 1]]); return [m?.get(\"a\"), m?.get(\"b\") ?? 0]; }", "[1, 0]"),
            // Brackets end the chain.
            ("{ var o = null; return (o?.a).b; }", "ERROR Cannot read properties of undefined (reading 'b')"),
            ("{ var o = null; return (o?.a)?.b; }", "undefined"),
            // Only null and undefined are skipped: calling something else is still an error.
            ("{ var f = 3; return f?.(1); }", "ERROR f is not a function"),
            ("{ var o = {f: 1}; return o.f?.(); }", "ERROR o.f is not a function"),
            ("{ var o = {}; return o.missing?.a.b; }", "undefined"),
            ("{ var o = {a: {}}; return o?.a.b.c; }", "ERROR Cannot read properties of undefined (reading 'c')"),
            // Reading or setting properties of null and undefined is a TypeError, worded as in JavaScript.
            ("{ var o = null; return o.a; }", "ERROR Cannot read properties of null (reading 'a')"),
            ("{ var o; return o[0]; }", "ERROR Cannot read properties of undefined (reading '0')"),
            ("{ var o; o.a = 1; }", "ERROR Cannot set properties of undefined (setting 'a')"),
            ("{ var o = null; o[\"k\"] = 1; }", "ERROR Cannot set properties of null (setting 'k')"),
            ("{ try { null.x(); } catch (e) { return [e.name, e.message]; } }", "[\"TypeError\", \"Cannot read properties of null (reading 'x')\"]"),
            ("{ var o = null; return o?.a.b; }", "undefined"),
        };

        // Each of these is a syntax error, as in JavaScript.
        private static readonly string[] invalid =
        {
            "1 || 2 ?? 3;",
            "1 ?? 2 || 3;",
            "1 && 2 ?? 3;",
            "1 ?? 2 && 3;",
            "var o = {}; o?.a = 1;",
            "var o = {}; o?.[0] = 1;",
            "var o = {}; o?.a += 1;",
            "o?.;",
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);
        public static IEnumerable<object[]> Programs => Cases(programs);
        public static IEnumerable<object[]> Invalid => invalid.Select(source => new object[] { source });

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Theory]
        [MemberData(nameof(Invalid))]
        public void DoesNotParse(string source) => Assert.Equal("ERROR Not complete", Run("{ " + source + " }"));
    }
}

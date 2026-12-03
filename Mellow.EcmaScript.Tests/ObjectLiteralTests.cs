using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Object literal shorthands: properties named by a variable, methods, getters and setters, and computed keys; and
    /// how getters and setters behave when an object is listed, copied or serialised.
    /// </summary>
    public class ObjectLiteralTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Shorthand properties
            ("{ var a = 1, b = \"x\"; return {a, b}; }", "{a: 1, b: \"x\"}"),
            ("{ var a = 1; return {a, c: 2}; }", "{a: 1, c: 2}"),
            ("{ var a = 1; return {a,}; }", "{a: 1}"),
            ("{ return {missing}; }", "ERROR missing is not defined"),

            // Methods
            ("{ var o = {n: 2, double() { return this.n * 2; }}; return o.double(); }", "4"),
            ("{ var o = {sum(a, b = 10) { return a + b; }}; return o.sum(1); }", "11"),
            ("{ var o = {m() {}}; return [typeof o.m, o.m.name]; }", "[\"function\", \"m\"]"),
            ("{ var o = {m() {}}; return Object.keys(o); }", "[\"m\"]"),
            ("{ var o = {get() { return 1; }, set() { return 2; }, static() { return 3; }}; return [o.get(), o.set(), o.static()]; }", "[1, 2, 3]"),
            ("{ var o = {if() { return 1; }}; return o.if(); }", "1"),
            ("{ var o = {\"a b\"() { return 1; }, 7() { return 7; }}; return [o[\"a b\"](), o[7]()]; }", "[1, 7]"),
            ("{ var f = {fn: function() {}, arrow: () => 1}; return [f.fn.name, f.arrow.name]; }", "[\"fn\", \"arrow\"]"),

            // Computed keys
            ("{ var k = \"key\"; return {[k]: 1}; }", "{key: 1}"),
            ("{ var i = 0; return {[\"a\" + ++i]: i, [\"a\" + ++i]: i}; }", "{a1: 1, a2: 2}"),
            ("{ return {[1 + 1]: \"two\"}[2]; }", "two"),
            ("{ var k = \"m\"; var o = {[k]() { return 5; }}; return [o.m(), o.m.name]; }", "[5, \"m\"]"),
            ("{ var log = []; var o = {[(log.push(\"k1\"), \"a\")]: log.push(\"v1\"), [(log.push(\"k2\"), \"b\")]: log.push(\"v2\")}; return log; }", "[\"k1\", \"v1\", \"k2\", \"v2\"]"),

            // Getters and setters
            ("{ var o = {get x() { return 42; }}; return o.x; }", "42"),
            ("{ var o = {_v: 1, get v() { return this._v; }, set v(x) { this._v = x * 2; }}; o.v = 5; return [o.v, o._v]; }", "[10, 10]"),
            ("{ var o = {get x() { return 1; }}; o.x = 2; }", "ERROR Cannot set property x, which has only a getter"),
            ("{ var o = {set x(v) { this.y = v; }}; o.x = 3; return [o.x, o.y]; }", "[undefined, 3]"),
            ("{ var o = {get x() { return 1; }, set x(v) {}}; return o; }", "{x: [Getter/Setter]}"),
            ("{ var o = {get x() { return 1; }}; return o; }", "{x: [Getter]}"),
            ("{ var o = {set x(v) {}}; return o; }", "{x: [Setter]}"),
            ("{ var o = {get x() { return 1; }, x: 2}; return o.x; }", "2"),
            ("{ var o = {x: 2, get x() { return 1; }}; return o.x; }", "1"),
            ("{ var o = {set x({a, b}) { this.sum = a + b; }}; o.x = {a: 1, b: 2}; return o.sum; }", "3"),
            ("{ var n = 0; var o = {get next() { return ++n; }}; o.next; o.next; return o.next; }", "3"),
            ("{ var o = {get [\"comp\" + \"uted\"]() { return 1; }}; return o.computed; }", "1"),
            ("{ var proto = {get double() { return this.n * 2; }}; var o = Object.create(proto); o.n = 4; return o.double; }", "8"),
            ("{ var proto = {set v(x) { this.seen = x; }}; var o = Object.create(proto); o.v = 1; return [o.seen, Object.keys(o)]; }", "[1, [\"seen\"]]"),

            // Getters are read when an object is listed, copied or serialised.
            ("{ var o = {a: 1, get b() { return 2; }}; return Object.values(o); }", "[1, 2]"),
            ("{ var o = {a: 1, get b() { return 2; }}; return Object.entries(o); }", "[[\"a\", 1], [\"b\", 2]]"),
            ("{ var o = {get b() { return 2; }}; return {...o}; }", "{b: 2}"),
            ("{ var o = {get b() { return 2; }}; return JSON.stringify(o); }", "{\"b\":2}"),
            ("{ var {b} = {get b() { return 2; }}; return b; }", "2"),
            ("{ var {...rest} = {get b() { return 2; }}; return rest; }", "{b: 2}"),
            ("{ var r = []; for (var k in {a: 1, get b() { return 2; }}) r.push(k); return r; }", "[\"a\", \"b\"]"),
            ("{ return \"b\" in {get b() { return 2; }}; }", "true"),
            ("{ var o = {get b() { return 2; }}; delete o.b; return o.b; }", "undefined"),
            ("{ return Map({get b() { return 2; }}); }", "Map(1) {\"b\" => 2}"),
        };

        private static readonly string[] invalid =
        {
            "({get x(a) { return 1; }});",
            "({set x() {}});",
            "({set x(a, b) {}});",
            "({[k]});",
            "({1});",
            "({\"a\"});",
            "({if});",
            "({m() });",
        };

        public static IEnumerable<object[]> Programs => Cases(programs);
        public static IEnumerable<object[]> Invalid => invalid.Select(source => new object[] { source });

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Theory]
        [MemberData(nameof(Invalid))]
        public void DoesNotParse(string source) => Assert.Equal("ERROR Not complete", Run("{ " + source + " }"));
    }
}

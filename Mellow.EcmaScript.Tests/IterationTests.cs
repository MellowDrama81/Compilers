using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary><c>for…of</c>, <c>for…in</c>, and the iterator protocol that <c>for…of</c>, spread and destructuring share.</summary>
    public class IterationTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            // Strings are stepped through by code point, so an emoji is one item.
            ("[...\"a😀\"].length", "2"),
            ("[...\"ab\"]", "[\"a\", \"b\"]"),
            ("Set(\"aab\").size", "2"),
            ("Set(Map([[1, 2]])).size", "1"),
            ("Map(Set([[1, 2]])).get(1)", "2"),
            ("[...Set([1, 2, 1])]", "[1, 2]"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            // for…of over each kind of iterable
            ("{ var s = 0; for (let x of [1, 2, 3]) s += x; return s; }", "6"),
            ("{ var r = []; for (const c of \"abc\") r.push(c); return r; }", "[\"a\", \"b\", \"c\"]"),
            ("{ var n = 0; for (const c of \"a😀b\") n++; return n; }", "3"),
            ("{ var r = []; for (const [k, v] of Map([[\"a\", 1], [\"b\", 2]])) r.push(k + v); return r; }", "[\"a1\", \"b2\"]"),
            ("{ var r = []; for (let x of Set([1, 1, 2])) r.push(x); return r; }", "[1, 2]"),
            ("{ var r = 0; for (var x of [1, 2]) r += x; return r; }", "3"),
            ("{ for (const x of []) return 1; return 0; }", "0"),
            ("{ var r = []; for (const {a, b = 0} of [{a: 1}, {a: 2, b: 3}]) r.push(a + b); return r; }", "[1, 5]"),

            // An existing variable, property, element or pattern can receive each item.
            ("{ var x; for (x of [1, 2]) {} return x; }", "2"),
            ("{ let x; for (x of [1, 2]) {} return x; }", "2"),
            ("{ var o = {}; for (o.p of [1, 2]) {} return o; }", "{p: 2}"),
            ("{ var l = [0]; for (l[0] of [1, 2]) {} return l; }", "[2]"),
            ("{ var a; var b; for ([a, b] of [[1, 2], [3, 4]]) {} return [a, b]; }", "[3, 4]"),
            ("{ const x = 0; for (x of [1]) {} }", "ERROR Assignment to constant variable 'x'"),

            // A list is read live, as in JavaScript.
            ("{ var l = [1]; var r = []; for (const x of l) { r.push(x); if (x < 3) l.push(x + 1); } return r; }", "[1, 2, 3]"),
            ("{ var l = [1, 2, 3]; var r = []; for (const x of l) { r.push(x); l.pop(); } return r; }", "[1, 2]"),

            // break, continue, return and labels
            ("{ var r = []; for (const x of [1, 2, 3, 4]) { if (x == 2) continue; if (x == 4) break; r.push(x); } return r; }", "[1, 3]"),
            ("{ for (const x of [5, 6]) return x; }", "5"),
            ("{ var r = []; outer: for (const a of [1, 2]) for (const b of [1, 2]) { if (b == 2) continue outer; r.push([a, b]); } return r; }", "[[1, 1], [2, 1]]"),
            ("{ var r = []; outer: for (const a of [1, 2]) for (const b of [1, 2]) { if (a == 2) break outer; r.push([a, b]); } return r; }", "[[1, 1], [1, 2]]"),
            ("{ var f = function() { for (const x of [1, 2]) if (x == 2) return x * 10; }; return f(); }", "20"),

            // Each iteration has its own binding, so closures keep their own value; const can't be assigned, let can.
            ("{ var fs = []; for (let x of [1, 2]) fs.push(function() { return x; }); return [fs[0](), fs[1]()]; }", "[1, 2]"),
            ("{ var fs = []; for (const x of [1, 2]) fs.push(function() { return x; }); return [fs[0](), fs[1]()]; }", "[1, 2]"),
            ("{ for (const x of [1]) x = 2; }", "ERROR Assignment to constant variable 'x'"),
            ("{ var r = []; for (let x of [1, 2]) { x *= 10; r.push(x); } return r; }", "[10, 20]"),
            ("{ for (let x of [1]) {} return typeof x; }", "undefined"),

            // Only iterables can be looped over.
            ("{ var o = {}; for (const x of o) {} }", "ERROR o is not iterable, so it can't be looped over with for…of"),
            ("{ var n = 5; for (const x of n) {} }", "ERROR n is not iterable, so it can't be looped over with for…of"),
            ("{ var n = null; for (const x of n) {} }", "ERROR n is not iterable, so it can't be looped over with for…of"),

            // Destructuring takes items one at a time, and only as many as it needs.
            ("{ var [a, b] = \"hi\"; return b; }", "i"),
            ("{ var [first] = Set([3, 4]); return first; }", "3"),
            ("{ var [a, ...rest] = \"a😀b\"; return rest; }", "[\"😀\", \"b\"]"),
            ("{ var [k, v] = Map([[1, 2]]); return [k, v]; }", "[[1, 2], undefined]"),
            ("{ var l = [1, 2]; var [a, b = l.push(9)] = l; return [a, b, l]; }", "[1, 2, [1, 2]]"),
            ("{ var l = [1]; var [a, b = l.push(9)] = l; return [a, b, l]; }", "[1, 2, [1, 9]]"),

            // for…in: an object's keys, or a list's or string's indexes, always as strings.
            ("{ var r = []; for (const k in {a: 1, b: 2}) r.push(k); return r; }", "[\"a\", \"b\"]"),
            ("{ var r = []; for (let i in [7, 8]) r.push(i); return r; }", "[\"0\", \"1\"]"),
            ("{ var r = []; for (let i in \"ab\") r.push(i); return r; }", "[\"0\", \"1\"]"),
            ("{ var r = []; for (const k in {1: \"a\"}) r.push(typeof k); return r; }", "[\"string\"]"),
            ("{ var o = {a: 1, b: 2}; var s = 0; for (const k in o) s += o[k]; return s; }", "3"),
            ("{ var k; for (k in {x: 1}) {} return k; }", "x"),
            ("{ var o = {}; for (o.last in {x: 1, y: 2}) {} return o; }", "{last: \"y\"}"),
            ("{ for (const k in null) return 1; for (const k in undefined) return 2; for (const k in 5) return 3; return 0; }", "0"),
            ("{ for (const k in Map([[1, 2]])) return 1; return 0; }", "0"),
            ("{ var e = Error(\"x\"); e.code = 1; var r = []; for (const k in e) r.push(k); return r; }", "[\"code\"]"),
            // A key deleted before its turn is skipped, and one added during the loop isn't visited.
            ("{ var o = {a: 1, b: 2, c: 3}; var r = []; for (const k in o) { r.push(k); delete o.b; } return r; }", "[\"a\", \"c\"]"),
            ("{ var o = {a: 1}; var r = []; for (const k in o) { r.push(k); o.z = 1; } return r; }", "[\"a\"]"),
            ("{ var l = [1, 2, 3]; var r = []; for (const i in l) { r.push(i); l.pop(); } return r; }", "[\"0\", \"1\"]"),
            ("{ var r = []; for (const k in {a: 1, b: 2}) { if (k == \"b\") break; r.push(k); } return r; }", "[\"a\"]"),
            ("{ var fs = []; for (const k in {a: 1, b: 2}) fs.push(function() { return k; }); return [fs[0](), fs[1]()]; }", "[\"a\", \"b\"]"),

            // The in operator still works in an ordinary for loop's initialiser, in brackets.
            ("{ var r; for (r = (\"a\" in {a: 1}); false; ) {} return r; }", "true"),
            ("{ var n = 0; for (var i = 0; i < 3; i++) n++; return n; }", "3"),
            // of is only a keyword in for…of, so it can still be a name.
            ("{ var of = [1, 2]; var s = 0; for (const x of of) s += x; return s; }", "3"),
        };

        private static readonly string[] invalid =
        {
            "for (let x of [1], [2]) {}",
            "for (let x = 1 of [1]) {}",
            "for (const x, y of [1]) {}",
            "for (let x in) {}",
            "for (of [1]) {}",
            "for (1 of [1]) {}",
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

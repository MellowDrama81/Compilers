using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Spread syntax: <c>...</c> in array literals, call arguments and object literals.</summary>
    public class SpreadTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            // Arrays
            ("[...[1, 2], 0, ...[3], ...[]]", "[1, 2, 0, 3]"),
            ("[...[]]", "[]"),
            ("[...[[1], [2]]]", "[[1], [2]]"),
            ("[... [1]]", "[1]"),
            ("[...[1],]", "[1]"),
            ("[...\"hi\"]", "[\"h\", \"i\"]"),
            ("[...\"\"]", "[]"),
            ("[...Set([1, 1, 2])]", "[1, 2]"),
            ("[...Map([[\"k\", 1], [\"j\", 2]])]", "[[\"k\", 1], [\"j\", 2]]"),
            ("[...[1, 2].map(function(x) { return x * 2; })]", "[2, 4]"),
            ("[...[3, 1, 2]].sort()", "[1, 2, 3]"),
            // Calls
            ("Math.max(...[3, 9, 2])", "9"),
            ("Math.max(1, ...[3], 2, ...[])", "3"),
            ("String(...[\"a\", \"b\"])", "a"),
            // Objects
            ("{...{a: 1, b: 2}, b: 3, ...{c: 4}}", "{a: 1, b: 3, c: 4}"),
            ("{b: 3, ...{a: 1, b: 2}}", "{b: 2, a: 1}"),
            ("{...{a: 1},}", "{a: 1}"),
            ("{...[7, 8]}", "{0: 7, 1: 8}"),
            ("{...\"xy\"}", "{0: \"x\", 1: \"y\"}"),
            ("{...null, ...undefined, ...5, ...true, ...Map([[1, 2]]), ...Set([1])}", "{}"),
            ("{...Error(\"m\")}", "{}"),
            ("{...{a: {b: 1}}}.a.b", "1"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var f = function(a, b, c) { return [a, b, c]; }; return [f(...[1, 2]), f(0, ...[1], 2), f(...[1, 2, 3, 4])]; }", "[[1, 2, undefined], [0, 1, 2], [1, 2, 3]]"),
            ("{ var f = function(...r) { return r; }; return f(...[1, 2], 3, ...[4]); }", "[1, 2, 3, 4]"),
            ("{ var f = function(a, ...r) { return [a, r]; }; var args = [1, 2, 3]; return f(...args); }", "[1, [2, 3]]"),
            ("{ var a = [1]; a.push(...[2, 3]); return a; }", "[1, 2, 3]"),
            ("{ var o = {v: 2, f: function(...r) { return this.v + r.length; }}; return [o.f(...[1, 2]), o?.f(...[1])]; }", "[4, 3]"),
            ("{ var f = null; var calls = 0; f?.(...[calls += 1]); return calls; }", "0"),
            // Spreading copies: the new list or object is separate from the original.
            ("{ var a = [1, 2]; var b = [...a]; b.push(3); return [a, b, a === b]; }", "[[1, 2], [1, 2, 3], false]"),
            ("{ var o = {a: 1}; var c = {...o}; c.a = 2; return [o.a, c.a]; }", "[1, 2]"),
            // But only one level deep.
            ("{ var o = {inner: {x: 1}}; var c = {...o}; c.inner.x = 2; return o.inner.x; }", "2"),
            ("{ var defaults = {color: \"red\", size: 1}; var options = {size: 3}; return {...defaults, ...options}; }", "{color: \"red\", size: 3}"),
            ("{ var a = [1, 2]; return [...a, ...a]; }", "[1, 2, 1, 2]"),
            ("{ var a = [1]; a.push(...a); return a; }", "[1, 1]"),
            // Items and properties are evaluated left to right.
            ("{ var log = []; var f = function(x) { log.push(x); return [x]; }; [f(1), ...f(2), f(3)]; return log; }", "[1, 2, 3]"),
            ("{ var log = []; var f = function(x) { log.push(x); return {}; }; ({a: f(1), ...f(2), b: f(3)}); return log; }", "[1, 2, 3]"),
            ("{ var e = Error(\"m\"); e.code = 5; return {...e}; }", "{code: 5}"),
            // Spreading something that isn't a list, string, Set or Map into a list or call is a TypeError.
            ("{ return [...5]; }", "ERROR 5 is not iterable, so it can't be spread"),
            ("{ return [...null]; }", "ERROR null is not iterable, so it can't be spread"),
            ("{ var o = {}; return [...o]; }", "ERROR o is not iterable, so it can't be spread"),
            ("{ var o; return Math.max(...o); }", "ERROR o is not iterable, so it can't be spread"),
            ("{ try { [...{}]; } catch (e) { return e.name; } }", "TypeError"),
            ("{ var x = [1]; return [...x...x]; }", "ERROR Not complete"),
            ("{ return [...]; }", "ERROR Not complete"),
            ("{ return {...}; }", "ERROR Not complete"),
            ("{ return [.. [1]]; }", "ERROR Not complete"),
            // Literals print as written in error messages.
            ("{ return 5(); }", "ERROR 5 is not a function"),
            ("{ return \"text\"(); }", "ERROR \"text\" is not a function"),
            ("{ return null(); }", "ERROR null is not a function"),
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);
        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

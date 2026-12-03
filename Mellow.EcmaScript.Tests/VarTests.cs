using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary><c>var</c>: scoped to its function or program, hoisted as <c>undefined</c>, and declarable more than once.</summary>
    public class VarTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Hoisted to the top of the function, as undefined.
            ("{ function f() { return v; var v = 3; } return f(); }", "undefined"),
            ("{ function f() { v = 3; return v; var v; } return f(); }", "3"),
            ("{ var x = 10; function f() { var r = x; var x = 2; return r; } return f(); }", "undefined"),
            ("{ return typeof later; var later = 1; }", "undefined"),

            // Scoped to the function, not the block.
            ("{ var x = 1; { var x = 2; } return x; }", "2"),
            ("{ function f() { if (true) { var y = 5; } return y; } return f(); }", "5"),
            ("{ function f() { if (false) { var y = 5; } return y; } return f(); }", "undefined"),
            ("{ function f() { { var a = 1; } { var b = a + 1; } return [a, b]; } return f(); }", "[1, 2]"),
            ("{ for (var i = 0; i < 3; i++) {} return i; }", "3"),
            ("{ for (var k in {a: 1, b: 2}) {} return k; }", "b"),
            ("{ for (var item of [1, 2, 3]) {} return item; }", "3"),
            ("{ while (true) { var w = 4; break; } return w; }", "4"),
            ("{ try { var t = 1; } catch (e) { var u = 2; } finally { var v = 3; } return [t, u, v]; }", "[1, undefined, 3]"),
            ("{ switch (2) { case 1: var s = 1; break; case 2: var r = 2; } return [s, r]; }", "[undefined, 2]"),
            ("{ label: { var l = 7; break label; } return l; }", "7"),
            ("{ var {a, b: [c]} = {a: 1, b: [2]}; return [a, c]; }", "[1, 2]"),
            ("{ function f() { if (true) { var [p, q] = [1, 2]; } return p + q; } return f(); }", "3"),

            // Closures share one variable, unlike let's binding per iteration.
            ("{ var fs = []; for (var i = 0; i < 3; i++) fs.push(() => i); return fs.map(f => f()); }", "[3, 3, 3]"),
            ("{ var fs = []; for (let i = 0; i < 3; i++) fs.push(() => i); return fs.map(f => f()); }", "[0, 1, 2]"),

            // Redeclaring is allowed; a declaration without a value leaves the variable as it is.
            ("{ var a = 1; var a; return a; }", "1"),
            ("{ var a = 1; var a = 2; return a; }", "2"),
            ("{ function f(x) { var x; return x; } return f(9); }", "9"),
            ("{ function f(x) { var x = 2; return x; } return f(9); }", "2"),
            ("{ function f() { var arguments = 5; return arguments; } return f(1); }", "5"),

            // Each function has its own.
            ("{ var n = 1; function f() { var n = 2; return n; } f(); return n; }", "1"),
            ("{ function f() { var inner = 1; } f(); return typeof inner; }", "undefined"),
            ("{ var x = 1; var g = () => { var x = 2; return x; }; return [g(), x]; }", "[2, 1]"),
            ("{ function* g() { yield v; var v = 1; yield v; } return [...g()]; }", "[undefined, 1]"),
            ("{ async function f() { await null; if (true) { var a = 3; } return a; } var r; f().then(v => r = v); return 0; }", "0"),

            // let, const and class can't share a name with a var in the same block.
            ("{ var a = 1; let a = 2; }", "ERROR a already declared"),
            ("{ let a = 1; var a = 2; }", "ERROR a already declared"),
            ("{ let a = 1; { var a = 2; } }", "ERROR a already declared"),
            ("{ var a = 1; { let a = 2; } return a; }", "1"),
            ("{ const c = 1; if (true) { var c = 2; } }", "ERROR c already declared"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

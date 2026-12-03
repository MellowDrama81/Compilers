using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// <c>let</c> and <c>const</c>: block scope, the temporal dead zone, read-only constants, and a fresh binding for
    /// each iteration of a <c>for (let ...)</c> loop.
    /// </summary>
    public class ScopeTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ let a = 1; let b = a + 1; return [a, b]; }", "[1, 2]"),
            ("{ let a; return a; }", "undefined"),
            ("{ let a = 1, b = a * 2, c; return [a, b, c]; }", "[1, 2, undefined]"),
            ("{ let a = 1; a = 2; a++; return a; }", "3"),
            ("{ const a = 5; return a; }", "5"),
            ("{ const a = 1, b = a + 1; return b; }", "2"),
            ("{ const f = function() { return 1; }; return f(); }", "1"),
            ("{ let [a = 1, b = a] = []; return [a, b]; }", "[1, 1]"),
            ("{ let {a, ...rest} = {a: 1, b: 2}; return rest; }", "{b: 2}"),
            ("{ const [a, b] = [1, 2]; return a + b; }", "3"),
            ("{ let Math = 1; return Math; }", "1"),
            ("{ try { throw 1; } catch (e) { let copy = e; return copy; } }", "1"),

            // const can't be assigned, by any operator, but what it holds can still change.
            ("{ const a = 5; a = 6; }", "ERROR Assignment to constant variable 'a'"),
            ("{ const a = 5; a++; }", "ERROR Assignment to constant variable 'a'"),
            ("{ const a = 5; --a; }", "ERROR Assignment to constant variable 'a'"),
            ("{ const a = 5; a += 1; }", "ERROR Assignment to constant variable 'a'"),
            ("{ const a = null; a ??= 1; }", "ERROR Assignment to constant variable 'a'"),
            ("{ const a = 1; a ??= 2; return a; }", "1"),
            ("{ const a = 1; [a] = [2]; }", "ERROR Assignment to constant variable 'a'"),
            ("{ const {a} = {a: 1}; a = 2; }", "ERROR Assignment to constant variable 'a'"),
            ("{ const a = 1; var f = function() { a = 2; }; f(); }", "ERROR Assignment to constant variable 'a'"),
            ("{ const o = {n: 1}; o.n = 2; return o; }", "{n: 2}"),
            ("{ const l = [1]; l.push(2); return l; }", "[1, 2]"),
            ("{ const Math = 1; Math = 2; }", "ERROR Assignment to constant variable 'Math'"),
            ("{ const a = 1; { let a = 2; a = 3; } return a; }", "1"),

            // Block scope
            ("{ let x = 1; { let x = 2; } return x; }", "1"),
            ("{ { let x = 2; } return typeof x; }", "undefined"),
            ("{ let x = 1; { x = 2; } return x; }", "2"),

            // The temporal dead zone: a let or const name exists from the start of its block, but can't be used until
            // its declaration has run, even if an outer scope has the same name.
            ("{ return x; let x = 1; }", "ERROR Cannot access 'x' before initialization"),
            ("{ x = 1; let x; }", "ERROR Cannot access 'x' before initialization"),
            ("{ let x = x + 1; }", "ERROR Cannot access 'x' before initialization"),
            ("{ let x = 1; { let y = x; let x = 2; } }", "ERROR Cannot access 'x' before initialization"),
            ("{ typeof x; const x = 1; }", "ERROR Cannot access 'x' before initialization"),
            ("{ function f() { return x; } f(); let x = 3; }", "ERROR Cannot access 'x' before initialization"),
            ("{ function f() { return x; } let x = 3; return f(); }", "3"),
            ("{ let f = function() { return g(); }; let g = function() { return 7; }; return f(); }", "7"),
            ("{ try { y; } catch (e) { return e.name; } let y; }", "ReferenceError"),

            // Declaring a name twice in one scope is an error, whatever the keywords.
            ("{ let a = 1; let a = 2; }", "ERROR a already declared"),
            ("{ let a = 1; var a = 2; }", "ERROR a already declared"),
            ("{ var a = 1; let a = 2; }", "ERROR a already declared"),
            ("{ const a = 1; let a = 2; }", "ERROR a already declared"),
            ("{ let a = 1, a = 2; }", "ERROR a already declared"),

            // Each iteration of a for (let ...) loop has its own copy of the loop variables, so closures keep their own.
            ("{ var fs = []; for (let i = 0; i < 3; i++) fs.push(function() { return i; }); return fs.map(function(f) { return f(); }); }", "[0, 1, 2]"),
            ("{ var fs = []; for (var i = 0; i < 3; i++) fs.push(function() { return i; }); return fs.map(function(f) { return f(); }); }", "[3, 3, 3]"),
            // The copy is made after the body, so changes the body makes carry over.
            ("{ var r = []; for (let i = 0; i < 5; i++) { r.push(i); i++; } return r; }", "[0, 2, 4]"),
            ("{ var fs = []; for (let i = 0, j = 10; i < 2; i++, j--) fs.push(function() { return [i, j]; }); return [fs[0](), fs[1]()]; }", "[[0, 10], [1, 9]]"),
            ("{ let n = 0; for (let i = 0; i < 3; i++) { let i = 10; n += i; } return n; }", "30"),
            ("{ for (let i = 0; i < 2; i++) {} return typeof i; }", "undefined"),
            ("{ for (const i = 0; ; ) { return i; } }", "0"),
            ("{ for (const i = 0; i < 1; i++) {} }", "ERROR Assignment to constant variable 'i'"),
            ("{ var r = []; outer: for (let i = 0; i < 3; i++) { for (let j = 0; j < 3; j++) { if (j == 1) continue outer; r.push([i, j]); } } return r; }", "[[0, 0], [1, 0], [2, 0]]"),
            ("{ var f; for (let i = 0; i < 3; i++) { if (i == 1) { f = function() { return i; }; break; } } return f(); }", "1"),

            // A switch's clauses share one scope.
            ("{ switch (1) { case 1: let a = 1; return a; } }", "1"),
            ("{ let x = 1; switch (x) { case 1: let x = 2; return x; } }", "2"),
            ("{ switch (2) { case 1: let a = 1; break; case 2: return a; } }", "ERROR Cannot access 'a' before initialization"),
        };

        private static readonly string[] invalid =
        {
            "const a;",
            "const a = 1, b;",
            "const [a];",
            "let;",
            "var let = 1;",
            "let const = 1;",
            "let let = 1;",
            "var a = 1, let b = 2;",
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

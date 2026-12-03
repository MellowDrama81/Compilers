using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// JavaScript's syntax that this language used to lack: programs without braces, automatic semicolon insertion and
    /// the places a line break isn't allowed, single-quoted strings, the <c>\x</c> and <c>\u{...}</c> escapes, and named
    /// function and class expressions. Programs here go through <see cref="Interpreter.Run"/>, as a host's would.
    /// </summary>
    public class SemicolonTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // The README's examples
            ("const x = 6\nreturn x * 7", "42"),
            ("let total = 0\nfor (const n of [1, 2, 3]) total += n\nconst doubled = [1, 2, 3]\n  .map(n => n * 2)          // a line starting with . carries the statement on\nreturn [total, doubled]",
             "[6, [2, 4, 6]]"),

            // Programs without braces, and the last statement without a ;
            ("let a = 1\nlet b = 2\nreturn a + b", "3"),
            ("return 1", "1"),
            ("", "undefined"),
            ("// just a comment", "undefined"),
            ("{ return 'block' }", "block"),
            ("let x = 1; let y = 2\nreturn x + y", "3"),

            // A line break ends a statement only when the next line can't carry it on.
            ("let a = 1 +\n  2\nreturn a", "3"),
            ("const xs = [1, 2, 3]\n  .map(x => x * 2)\n  .filter(x => x > 2)\nreturn xs", "[4, 6]"),
            ("let a = 1\nlet b = a\n(function() { return 5 })\nreturn b", "ERROR a is not a function"),
            ("let s = 'a'\ns += 'b'\nreturn `${s}!`", "ab!"),
            ("let t = 1 // a comment ends the line too\nreturn t", "1"),
            ("let u = 1 /* this one doesn't */ + 1\nreturn u", "2"),
            ("let v = 5\n\n\nreturn v", "5"),

            // No line break allowed: after return, throw, break and continue, before a postfix ++ or --, and before =>
            ("function g() {\n  return\n  42\n}\nreturn g()", "undefined"),
            ("let i = 1\nlet j = i\n++i\nreturn [i, j]", "[2, 1]"),
            ("const o = { a: 1 }\nreturn o.a\n++o.a", "1"),
            ("outer: for (let i = 0; i < 2; i++) { for (;;) { break\nouter } }\nreturn 'escaped'", "escaped"),
            ("try { throw\nError('x') } catch (e) { return e.message }", "ERROR Not complete"),
            ("const f = x\n=> x", "ERROR Not complete"),
            ("function* g() { yield\n1 }\nreturn [...g()]", "[undefined]"),

            // A } ends the statement before it, in a block or anywhere else.
            ("function f(x) {\n  if (!x) return\n  return x * 2\n}\nreturn [f(0), f(2)]", "[undefined, 4]"),
            ("const f = () => { if (true) return 1 }\nreturn f()", "1"),
            ("function f() { if (false) return 1 }\nreturn f()", "undefined"),
            ("class P { x = 1; y = 2 }\nreturn new P()", "P {x: 1, y: 2}"),
            ("class P {\n  x = 1\n  y = 2\n  sum() { return this.x + this.y }\n}\nreturn new P().sum()", "3"),
            ("switch (1) { case 1: return 'one' }", "one"),
            ("let n = 0\ndo n++; while (n < 3)\nreturn n", "3"),
            ("let n = 0\ndo n++ while (n < 3)\nreturn n", "ERROR Not complete"),
            ("let o = {}\nreturn o", "{}"),

            // Single quotes and escapes
            ("return ['it\\'s', \"\\x41\\u{1F600}\".length, 'a' + \"b\", 'abc'[1], typeof 'x'[0], '\\u{41}']", "[\"it's\", 3, \"ab\", \"b\", \"string\", \"A\"]"),
            ("return 'say \"hi\"'", "say \"hi\""),

            // Named function and class expressions
            ("const fact = function f(n) { return n < 2 ? 1 : n * f(n - 1) }\nreturn [fact(5), fact.name, typeof f]", "[120, \"f\", \"undefined\"]"),
            ("const r = (function g() { return typeof g })()\nreturn [r, typeof g]", "[\"function\", \"undefined\"]"),
            ("const C = class Point { static make() { return new Point() } }\nreturn [C.name, C.make() instanceof C, typeof Point]", "[\"Point\", true, \"undefined\"]"),
            ("const g = function* gen() { yield 1 }, h = async function load() { return 2 }\nreturn [g.name, [...g()], h.name, await h()]", "[\"gen\", [1], \"load\", 2]"),
            ("function f() { return 1 }\nreturn f()", "1"),
            ("function outer() {}\n(function inner() {})\nreturn typeof inner", "undefined"),
            ("const f = function g() { g = 1 }\nf()", "ERROR Assignment to constant variable 'g'"),
        };

        public static IEnumerable<object[]> Programs => programs.Select(test => new object[] { test.Source, test.Expected });

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        internal static string Run(string source)
        {
            try { return ScriptRunner.Show(Interpreter.Run(source)); }
            catch (ParseException) { return "ERROR Not complete"; }
            catch (Exception exception) { return "ERROR " + exception.Message; }
        }

        /// <summary>Putting a ; before a } and parsing again doesn't move where a later syntax error is reported.</summary>
        [Fact]
        public void ErrorsAfterAnInsertedSemicolonAreWhereTheyWere()
        {
            ParseException exception = Assert.Throws<ParseException>(() => Interpreter.Parse("function f() { if (a) return }\nlet x = = 1"));
            Assert.Equal("Not complete: unexpected '=' at line 2, column 9", exception.Message);
            Assert.Equal(39, exception.Index);
        }

        [Fact]
        public void BracesStillMakeOneBlock()
        {
            Block program = Interpreter.Parse("{ let a = 1 }");
            Assert.NotNull(program.Left);
        }
    }
}

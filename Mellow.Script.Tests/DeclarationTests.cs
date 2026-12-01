using static Mellow.Script.Tests.ScriptRunner;

namespace Mellow.Script.Tests
{
    /// <summary><c>var</c> with several declarators, and <c>for</c> loops with parts left out.</summary>
    public class DeclarationTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Several declarators, each initialised in turn, so later ones can use earlier ones.
            ("{ var a = 1, b = a + 1, c; return [a, b, c]; }", "[1, 2, undefined]"),
            ("{ var a, b; a = 1; return [a, b]; }", "[1, undefined]"),
            ("{ var [a, b] = [1, 2], {c} = {c: 3}, d = a + c; return [a, b, c, d]; }", "[1, 2, 3, 4]"),
            ("{ var a = 1, a = 2; }", "ERROR a already declared"),
            // An initialiser can't use the comma operator without brackets; with them it can.
            ("{ var a = (1, 2); return a; }", "2"),
            // for loops: each part can be left out.
            ("{ var n = 0; for (;;) { n++; if (n == 3) break; } return n; }", "3"),
            ("{ var i = 0; for (; i < 3;) i++; return i; }", "3"),
            ("{ var i = 0; for (; i < 3; i++); return i; }", "3"),
            ("{ var n = 0; for (var i = 0; ; i++) { if (i == 4) break; n += i; } return n; }", "6"),
            ("{ var i = 0; for (i = 5; i < 7; i++) {} return i; }", "7"),
            ("{ for (;;) return 7; }", "7"),
            ("{ var i = 0; for (; i < 2; ) { i++; } return i; }", "2"),
            // continue still runs the step.
            ("{ var s = 0; for (var i = 0; i < 5; i++) { if (i % 2) continue; s += i; } return s; }", "6"),
            // A declaration in the initialiser is scoped to the loop, and can declare several names.
            ("{ var s = 0; for (var i = 0, n = 3; i < n; i++) s += i; return [s, typeof i]; }", "[3, \"undefined\"]"),
            ("{ var s = 0; for (var [i, n] = [0, 3]; i < n; i++) s += i; return s; }", "3"),
        };

        private static readonly string[] invalid =
        {
            "var;",
            "var a = 1,;",
            "var a b;",
            "var [a];",
            "for (;) {}",
            "for (;;;) {}",
            "for () {}",
            "var x = var y = 1;",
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

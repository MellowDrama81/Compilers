using Mellow.Compilers;
using Mellow.Script.External;
using Mellow.Script.Values;
using System.Text;
using static Mellow.Script.Tests.ScriptRunner;

namespace Mellow.Script.Tests
{
    /// <summary>Control flow: break and continue (with labels), switch and do-while.</summary>
    public class ControlFlowTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var i = 0; while (true) { i += 1; if (i == 3) break; } return i; }","3"),
            ("{ var s = 0; for (var i = 0; i < 10; i += 1) { if (i == 4) break; s += i; } return s; }","6"),
            ("{ var s = 0; for (var i = 0; i < 6; i += 1) { if (i % 2 == 0) continue; s += i; } return s; }","9"),
            ("{ var s = 0; var i = 0; while (i < 6) { i += 1; if (i % 2 == 0) continue; s += i; } return s; }","9"),
            ("{ var s = 0; for (var i = 0; i < 5; i += 1) if (i == 2) continue; else s += i; return s; }","8"),
            ("{ var s = 0; for (var i = 0; i < 3; i += 1) { for (var j = 0; j < 3; j += 1) { if (j == 1) break; s += 1; } } return s; }","3"),
            ("{ var s = 0; for (var i = 0; i < 3; i += 1) { { { if (i == 1) continue; } } s += 10; } return s; }","20"),
            ("{ for (var i = 0; i < 5; i += 1) { if (i == 2) return i; continue; } return -1; }","2"),
            ("{ var n = 0; while (true) { n += 1; if (n < 3) { continue; } break; } return n; }","3"),
            ("{ var breakfast = 1; var continued = 2; return breakfast + continued; }","3"),
            ("{ break; }","ERROR 'break' outside a loop"),
            ("{ var f = function() { continue; }; while (true) { f(); } }","ERROR 'continue' outside a loop"),
            ("{ var break = 1; }","ERROR Not complete"),
            ("{ var log = []; outer: for (var i = 0; i < 3; i += 1) { for (var j = 0; j < 3; j += 1) { if (j == 1) break outer; log.push([i, j]); } } return log; }", "[[0, 0]]"),
            ("{ var log = []; outer: for (var i = 0; i < 3; i += 1) { for (var j = 0; j < 3; j += 1) { if (j == 1) continue outer; log.push(i * 10 + j); } } return log; }", "[0, 10, 20]"),
            ("{ var i = 0; var n = 0; outer: while (i < 3) { i += 1; var j = 0; while (j < 5) { j += 1; if (j == 2) continue outer; n += 1; } } return n; }", "3"),
            ("{ var n = 0; loop: do { n += 1; if (n == 2) continue loop; if (n == 4) break loop; } while (true); return n; }", "4"),
            ("{ var log = []; block: { log.push(1); break block; log.push(2); } log.push(3); return log; }", "[1, 3]"),
            ("{ var r = 0; check: if (true) { r = 1; break check; r = 2; } return r; }", "1"),
            ("{ var log = []; s: switch (1) { case 1: for (var i = 0; i < 3; i += 1) { if (i == 1) break s; log.push(i); } log.push(\"no\"); } log.push(\"after\"); return log; }", "[0, \"after\"]"),
            ("{ var n = 0; loop: for (var i = 0; i < 5; i += 1) { switch (i) { case 2: break loop; } n += 1; } return n; }", "2"),
            ("{ var n = 0; loop: for (var i = 0; i < 3; i += 1) { switch (i) { case 1: break; } n += 1; } return n; }", "3"),
            ("{ var n = 0; a: b: for (var i = 0; i < 5; i += 1) { if (i == 1) continue a; if (i == 3) break b; n += 1; } return n; }", "2"),
            ("{ var log = []; outer: for (var i = 0; i < 3; i += 1) { try { if (i == 1) break outer; } finally { log.push(i); } } return log; }", "[0, 1]"),
            ("{ var n = 0; a: for (var i = 0; i < 2; i += 1) { n += 1; } a: for (var i = 0; i < 2; i += 1) { n += 10; break a; } return n; }", "12"),
            ("{ var a = 1; a: 2; return a; }", "1"),
            ("{ if (true) a: if (false) return 1; else return 2; return 3; }", "2"),
            ("{ var breakout = 1; breakout; continued: { breakout = 2; } return breakout; }", "2"),
            ("{ break nowhere; }", "ERROR 'break nowhere' doesn't match an enclosing label"),
            ("{ for (var i = 0; i < 2; i += 1) { continue nowhere; } }", "ERROR 'continue nowhere' doesn't match an enclosing label"),
            ("{ a: { continue a; } }", "ERROR 'continue a' must refer to a loop"),
            ("{ a: for (var i = 0; i < 2; i += 1) { var f = function() { break a; }; f(); } }", "ERROR 'break a' doesn't match an enclosing label"),
            ("{ var: for (;;) {} }", "ERROR Not complete"),
            ("{ var pick = function(x) { switch (x) { case 1: return \"one\"; case 2: case 3: return \"two or three\"; case \"a\": return \"letter\"; default: return \"other\"; } }; return [pick(1), pick(2), pick(3), pick(\"a\"), pick(9)]; }", "[\"one\", \"two or three\", \"two or three\", \"letter\", \"other\"]"),
            ("{ var pick = function(x) { switch (x) { case 1: return \"one\"; case 2: case 3: return \"two or three\"; case \"a\": return \"letter\"; default: return \"other\"; } }; return pick(1.0); }", "one"),
            ("{ var log = []; switch (1) { case 1: log.push(1); case 2: log.push(2); break; case 3: log.push(3); } return log; }", "[1, 2]"),
            ("{ var log = []; switch (2) { case 1: log.push(1); case 2: log.push(2); case 3: log.push(3); } return log; }", "[2, 3]"),
            ("{ var log = []; switch (5) { default: log.push(\"d\"); case 1: log.push(1); break; case 2: log.push(2); } return log; }", "[\"d\", 1]"),
            ("{ var log = []; switch (2) { default: log.push(\"d\"); case 1: log.push(1); break; case 2: log.push(2); } return log; }", "[2]"),
            ("{ var r = \"none\"; switch (5) { case 1: r = \"one\"; } return r; }", "none"),
            ("{ switch (1) { } return \"empty\"; }", "empty"),
            ("{ switch (1) { case 1: default: } return \"no statements\"; }", "no statements"),
            ("{ var log = []; var f = function(v) { log.push(v); return v; }; switch (2) { case f(1): break; case f(2): break; case f(3): break; } return log; }", "[1, 2]"),
            ("{ var x = 3; switch (x * 2) { case 2 + 4: return \"six\"; } return \"no\"; }", "six"),
            ("{ var n = 0; for (var i = 0; i < 3; i += 1) { switch (i) { case 1: break; default: n += 10; } n += 1; } return n; }", "23"),
            ("{ var n = 0; for (var i = 0; i < 4; i += 1) { switch (i) { case 1: continue; } n += 1; } return n; }", "3"),
            ("{ var n = 0; while (true) { switch (n) { case 3: return n; } n += 1; } }", "3"),
            ("{ var log = []; switch (1) { case 1: for (var i = 0; i < 5; i += 1) { if (i == 2) break; log.push(i); } log.push(\"after\"); } return log; }", "[0, 1, \"after\"]"),
            ("{ switch (1) { case 1: var a = 5; case 2: return a + 1; } }", "6"),
            ("{ switch (1) { case 1: var a = 5; } return a; }", "undefined"),
            ("{ switch (2) { case 1: { var inner = 1; } case 2: return \"ok\"; } }", "ok"),
            ("{ try { switch (1) { case 1: throw \"from case\"; } } catch (e) { return e; } }", "from case"),
            ("{ var defaulted = 1; var cases = 2; var switched = 3; return defaulted + cases + switched; }", "6"),
            ("{ switch (1) { default: return 1; default: return 2; } }", "ERROR A switch can't have more than one default clause"),
            ("{ switch (1) { case 1 return 1; } }", "ERROR Not complete"),
            ("{ switch (1) { case1: return 1; } }", "ERROR Not complete"),
            ("{ var default = 1; }", "ERROR Not complete"),
            ("{ continue; }", "ERROR 'continue' outside a loop"),
            ("{ switch (1) { case 1: continue; } }", "ERROR 'continue' outside a loop"),
            ("{ switch (\"1\") { case 1: return \"number\"; case \"1\": return \"string\"; } }", "string"),
            ("{ switch (1) { case \"1\": return \"loose\"; default: return \"strict\"; } }", "strict"),
            ("{ var i = 0; do { i += 1; } while (i < 3); return i; }", "3"),
            ("{ var n = 0; do { n += 1; } while (false); return n; }", "1"),
            ("{ var log = []; var i = 0; do { log.push(\"body\"); i += 1; } while ((function() { log.push(\"cond\"); return i < 2; })()); return log; }", "[\"body\", \"cond\", \"body\", \"cond\"]"),
            ("{ var i = 0; do i += 2; while (i < 5); return i; }", "6"),
            ("{ var i = 0; do{i += 1;}while(i < 2); return i; }", "2"),
            ("{ var i = 0; do/* c */i += 1; while (i < 2); return i; }", "2"),
            ("{ var i = 0; var s = 0; do { i += 1; if (i == 2) continue; s += i; } while (i < 4); return s; }", "8"),
            ("{ var n = 0; do { n += 1; continue; } while (false); return n; }", "1"),
            ("{ var i = 0; do { i += 1; if (i == 3) break; } while (true); return i; }", "3"),
            ("{ do { return \"r\"; } while (true); }", "r"),
            ("{ var s = 0; var i = 0; do { var j = 0; do { s += 1; j += 1; } while (j < 2); i += 1; } while (i < 3); return s; }", "6"),
            ("{ var i = 0; do { switch (i) { case 1: break; } i += 1; } while (i < 3); return i; }", "3"),
            ("{ var i = 0; do if (i < 10) i += 3; while (i < 5); return i; }", "6"),
            ("{ var i = 0; if (true) do i += 1; while (i < 2); else i = 99; return i; }", "2"),
            ("{ var dox = 0; dox += 1; while (false); return dox; }", "1"),
            ("{ var done = 1; var dot = 2; var double = 3; return done + dot + double; }", "6"),
            ("{ var do = 1; }", "ERROR Not complete"),
            ("{ do { } while (false) }", "ERROR Not complete"),
            ("{ do { } }", "ERROR Not complete"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

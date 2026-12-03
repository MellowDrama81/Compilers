using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Regular expressions: literals, flags and lastIndex, and the string methods that take them.</summary>
    public class RegexTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            ("/ab+c/gi", "/ab+c/gi"),
            ("/ab+c/gi.source", "ab+c"),
            ("/ab+c/gi.flags", "gi"),
            ("/a/g.global", "true"),
            ("/a/.global", "false"),
            ("/a/i.ignoreCase", "true"),
            ("/a/.missing", "undefined"),
            ("[/a/g, /b/]", "[/a/g, /b/]"),
            ("/[/]/.test(\"a/b\")", "true"),
            ("/a\\/b/.test(\"a/b\")", "true"),
            ("10 / 2 / 5", "1"),
            ("8 /2/ 2", "2"),
            ("/x/q", "ERROR Invalid regular expression flags 'q' in /x/q"),
            ("/x/gg", "ERROR Invalid regular expression flags 'gg' in /x/gg"),
            ("/^\\d+$/.test(\"123\")", "true"),
            ("/^\\d+$/.test(\"12a\")", "false"),
            ("/b/i.test(\"ABC\")", "true"),
            ("/(\\d+)-(\\d+)/.exec(\"x 12-34 y\")", "[\"12-34\", \"12\", \"34\"]"),
            ("/(\\d+)-(\\d+)/.exec(\"x 12-34 y\").index", "2"),
            ("/(\\d+)/.exec(\"x 12\").input", "x 12"),
            ("/z/.exec(\"abc\")", "null"),
            ("/a(b)?/.exec(\"a\")", "[\"a\", undefined]"),
            ("/a/.exec(\"a\").groups", "undefined"),
            ("/(?<year>\\d{4})-(?<month>\\d{2})/.exec(\"2026-11\").groups.month", "11"),
            ("/(?<y>\\d+)-(\\d+)/.exec(\"1-2\")[1]", "1"),
            ("/(?<y>\\d+)-(\\d+)/.exec(\"1-2\")[2]", "2"),
            ("/(?<c>a)\\k<c>/.test(\"aa\")", "true"),
            ("/(a)\\1/.test(\"aa\")", "true"),
            ("/(?:a)(b)/.exec(\"ab\")[1]", "b"),
            ("/(?<=\\$)\\d+/.exec(\"cost $42\")[0]", "42"),
            ("/(?<!\\$)\\b\\d+/.exec(\"$1 2\")[0]", "2"),
            ("\"a\\nb\".match(/^b/m)[0]", "b"),
            ("\"a\\nb\".match(/^b/)", "null"),
            ("/a.b/s.test(\"a\\nb\")", "true"),
            ("/a.b/.test(\"a\\nb\")", "false"),
            ("\"a1b22c333\".match(/\\d+/g)", "[\"1\", \"22\", \"333\"]"),
            ("\"abc\".match(/\\d/g)", "null"),
            ("\"2026-11-30\".match(/(\\d+)-(\\d+)/)[2]", "11"),
            ("\"a1\".match(/\\d/).length", "1"),
            ("\"a1b2\".matchAll(/[a-z](\\d)/g).map(function(m) { return m[1] + \"@\" + m.index; })", "[\"1@0\", \"2@2\"]"),
            ("\"ab\".matchAll(/a/)", "ERROR matchAll needs a regular expression with the g flag"),
            ("\"hello world\".search(/o/)", "4"),
            ("\"abc\".search(/z/)", "-1"),
            ("\"a.b\".search(\".\")", "0"),
            ("\"a-b_c\".replace(/[-_]/g, \" \")", "a b c"),
            ("\"a-b-c\".replace(/-/, \"+\")", "a+b-c"),
            ("\"John Smith\".replace(/(\\w+) (\\w+)/, \"$2, $1\")", "Smith, John"),
            ("\"2026-11\".replace(/(?<y>\\d+)-(?<m>\\d+)/, \"$<m>/$<y>\")", "11/2026"),
            ("\"abc\".replace(/b/, \"[$&]\")", "a[b]c"),
            ("\"abc\".replace(/b/, \"$`|$'\")", "aa|cc"),
            ("\"abc\".replace(/b/, \"$$\")", "a$c"),
            ("\"abc\".replace(/b/, \"$9\")", "a$9c"),
            ("\"a1b2\".replace(/\\d/g, function(d) { return d * 2; })", "a2b4"),
            ("\"x12\".replace(/(\\d)(\\d)/, function(m, a, b, i) { return [a, b, i].join(\",\"); })", "x1,2,1"),
            ("\"aaa\".replaceAll(/a/g, \"b\")", "bbb"),
            ("\"aaa\".replaceAll(/a/, \"b\")", "ERROR replaceAll needs a regular expression with the g flag"),
            ("\"abc\".replace(\"b\", \"[$&]\")", "a[b]c"),
            ("\"ab\".replaceAll(\"\", \"-\")", "-a-b-"),
            ("\"abc\".replace(\"b\", function(m) { return m.toUpperCase(); })", "aBc"),
            ("\"a1b22c\".split(/\\d+/)", "[\"a\", \"b\", \"c\"]"),
            ("\"a1b\".split(/(\\d)/)", "[\"a\", \"1\", \"b\"]"),
            ("\"abc\".split(/(?:)/)", "[\"a\", \"b\", \"c\"]"),
            ("\"\".split(/x/)", "[\"\"]"),
            ("\"\".split(/(?:)/)", "[]"),
            ("\"a1b\".split(/(x)?\\d/)", "[\"a\", undefined, \"b\"]"),
            ("\"a,b,c\".split(\",\", 2)", "[\"a\", \"b\"]"),
            ("\"a1b2c3\".split(/\\d/, 2)", "[\"a\", \"b\"]"),
            ("RegExp(\"a+b\", \"g\").test(\"aab\")", "true"),
            ("RegExp(\"\\\\d\").source", "\\d"),
            ("RegExp(/x/g).flags", "g"),
            ("RegExp(/x/g, \"i\").flags", "i"),
            ("RegExp(\"a.c\").test(\"abc\")", "true"),
            ("JSON.stringify({r: /x/})", "{\"r\":{}}"),
            // flag properties and two-digit group references
            ("/a/m.multiline", "true"),
            ("/a/.multiline", "false"),
            ("/a/s.dotAll", "true"),
            ("/a/y.sticky", "true"),
            ("/a/u.unicode", "true"),
            ("/a/gimsuy.flags", "gimsuy"),
            ("\"abcdefghijk\".replace(/(a)(b)(c)(d)(e)(f)(g)(h)(i)(j)(k)/, \"$11-$10-$1\")", "k-j-a"),
            ("\"ab\".replace(/(a)/, \"$10\")", "a0b"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var r = /a/g; var s = \"aXa\"; return [r.test(s), r.lastIndex, r.test(s), r.lastIndex, r.test(s), r.lastIndex]; }", "[true, 1, true, 3, false, 0]"),
            ("{ var r = /\\d/g; var s = \"a1b2c3\"; var found = []; var m = r.exec(s); while (m != null) { found.push(m[0] + \"@\" + m.index); m = r.exec(s); } return found; }", "[\"1@1\", \"2@3\", \"3@5\"]"),
            ("{ var r = /a/y; var first = r.test(\"ba\"); var after = r.lastIndex; r.lastIndex = 1; return [first, after, r.test(\"ba\"), r.lastIndex]; }", "[false, 0, true, 2]"),
            ("{ var r = /a/; r.test(\"a\"); return r.lastIndex; }", "0"),
            ("{ var results = []; for (var i = 0; i < 2; i += 1) { var r = /a/g; results.push(r.test(\"a\")); } return results; }", "[true, true]"),
            ("{ var r = /a/g; r.test(\"a\"); \"aa\".match(r); return r.lastIndex; }", "0"),
            ("{ try { /(/.test(\"x\"); } catch (e) { return e.message.startsWith(\"Invalid regular expression /(/\"); } }", "true"),
            ("{ try { RegExp(\"[\"); } catch (e) { return e.message.startsWith(\"Invalid regular expression\"); } }", "true"),
            ("{ var r = /a/; r.source = \"b\"; }", "ERROR Only lastIndex can be set on a regular expression"),
            ("{ var a = 6; return [a / 2 / 3, /2/.test(\"2\")]; }", "[1, true]"),
            ("{ var x = 6 / 2; /* c */ var r = /b/; return [x, r.test(\"b\")]; }", "[3, true]"),
            ("{ /x/.test(\"x\"); return 1; }", "1"),
            ("{ var words = \"The quick brown fox\".split(/\\s+/); return words.filter(function(w) { return /^[a-z]/.test(w); }); }", "[\"quick\", \"brown\", \"fox\"]"),
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Fact]
        public void RunawayRegexTimesOut()
        {
            // Catastrophic backtracking is stopped by the match timeout rather than hanging the host.
            IValue result = Interpreter.Run("{ try { /(a+)+$/.test(\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!\"); return \"finished\"; } catch (e) { return e.name; } }");
            Assert.Equal(new StringValue("RegexMatchTimeoutException"), result);
        }
    }
}

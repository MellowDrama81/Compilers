using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Comments: where they can go, look-alikes that aren't comments, and the trailing newline a line comment needs.</summary>
    public class CommentTests
    {
        // Run through Interpreter.Run, which adds the trailing newline a final line comment needs.
        private static readonly (string Source, string Expected)[] commentedPrograms =
        {
            ("{ // set up\n var a = 1; // one\n return a; }", "1"),
            ("{ // return 5;\n return 1; }", "1"),
            ("{ /* return 5; */ return 1; }", "1"),
            ("{ return 1; } // trailing comment with no newline", "1"),
            ("{ return 1; } /* end */", "1"),
            ("// leading comment\n{ return 1; }", "1"),
            ("{ // windows line ending\r\n return 1; }", "1"),
            ("{ /* block */ var a = /* inline */ 2; return a * /* x */ 3; }", "6"),
            ("{ /* multi\n line\n comment */ return 1; }", "1"),
            ("{ /** stars **/ return 1; }", "1"),
            ("{ /* a * b / c */ return 1; }", "1"),
            ("{ return \"http://example.com\"; }", "http://example.com"),
            ("{ return \"/* not a comment */\"; }", "/* not a comment */"),
            ("{ var a = 6; return a /2 / 3; }", "1"),
            ("{ return/* why */1; }", "1"),
            ("{ var/*c*/x = 2; return x; }", "2"),
            ("{ if (false) { } else // note\n return 2; }", "2"),
            ("{ var f = function(a, // first\n b) { return a + b; }; return f(1, 2); }", "3"),
            ("{ return [1, // one\n 2]; }", "[1, 2]"),
            ("{ return {a: 1 /* first */, b: 2}; }", "{a: 1, b: 2}"),
            ("{ /* unterminated return 1; }", "ERROR Not complete"),
            ("{ /* a */ return 1; */ }", "ERROR Not complete"),
            ("{ / / not a comment\n return 1; }", "ERROR Not complete"),
        };

        public static IEnumerable<object[]> CommentedPrograms => Cases(commentedPrograms);

        [Theory]
        [MemberData(nameof(CommentedPrograms))]
        public void IgnoresComments(string source, string expected)
        {
            string actual;
            try { actual = Show(Interpreter.Run(source)); }
            catch (ParseException) { actual = "ERROR Not complete"; }
            catch (Exception exception) { actual = "ERROR " + exception.Message; }
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void EvaluatesExpressionsWithComments()
        {
            Assert.Equal(new IntegerValue(3), Interpreter.Evaluate("1 + 2 // three"));
        }

        [Fact]
        public void LineCommentOnLastLineNeedsNewlineWithoutInterpreter()
        {
            // A line comment includes its newline, so it can't end early and expose the rest of the line as code.
            Assert.ThrowsAny<Exception>(() => Parser.Parse<Block>("{ return 1; } // no newline"));
            Assert.NotNull(Parser.Parse<Block>("{ return 1; } // newline\n"));
        }
    }
}

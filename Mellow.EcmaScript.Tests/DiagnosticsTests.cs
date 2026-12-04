using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Where problems are reported: syntax errors with a line and column, and errors' stack traces; and the numeric
    /// literals added alongside (exponents, other bases and separators).
    /// </summary>
    public class DiagnosticsTests
    {
        [Theory]
        [InlineData("{ var x = ; }", "Not complete: unexpected ';' at line 1, column 11", 10)]
        [InlineData("{\n  var a = 1;\n  a +* 2;\n}", "Not complete: unexpected '*' at line 3, column 6", 20)]
        [InlineData("{ return 1 2 }", "Not complete: unexpected '2' at line 1, column 12", 11)]
        [InlineData("{ var s = \"unfinished; }", "Not complete: unexpected end of input at line 1, column 25", 24)]
        [InlineData("{ if (x) {", "Not complete: unexpected end of input at line 1, column 11", 10)]
        [InlineData("{ var 1x = 2; }", "Not complete: unexpected '1' at line 1, column 7", 6)]
        [InlineData("{ f(a b); }", "Not complete: unexpected 'b' at line 1, column 7", 6)]
        [InlineData("{ x = 'ab; }", "Not complete: unexpected end of input at line 1, column 13", 12)]
        public void SyntaxErrorsSayWhere(string source, string message, int index)
        {
            ParseException exception = Assert.Throws<ParseException>(() => Interpreter.Parse(source));
            Assert.Equal(message, exception.Message);
            Assert.Equal(index, exception.Index);
        }

        [Fact]
        public void EndOfInputIsReportedAfterTheLastCode()
        {
            ParseException exception = Assert.Throws<ParseException>(() => Interpreter.Parse("{\n  var a = [1, 2\n\n"));
            Assert.True(exception.IsEndOfInput);
            Assert.Null(exception.Character);
            Assert.Equal((2, 16), (exception.Line, exception.Column));
        }

        [Fact]
        public void TokensKnowTheirLineAndColumn()
        {
            Operators.Arithmetic.Addition addition = (Operators.Arithmetic.Addition)Parser.Parse<IExpression>("1 +\n  f(x)");
            Call call = (Call)addition.Right;
            Assert.Equal((2, 4), (call.LeftBracket.Line, call.LeftBracket.Column));
        }

        private const string program = @"{
    function check(value) {
        if (value < 0) throw RangeError(""negative: "" + value);
        return value;
    }
    function total(values) {
        return values.map(check).length;
    }
    function run() {
        return check(-1);
    }
    function lookup() {
        var missing = null;
        return missing.name;
    }
    try { run(); } catch (e) { stacks.push(e.stack); }
    try { lookup(); } catch (e) { stacks.push(e.stack); }
    try { new Thing(); } catch (e) { stacks.push(e.stack); }
    class Thing { constructor() { throw Error(""in constructor""); } }
    try { new Thing(); } catch (e) { stacks.push(e.stack); }
    var e = Error(""top"");
    stacks.push(e.stack);
    e.stack = ""replaced"";
    stacks.push(e.stack);
    run();
}";

        [Fact]
        public void ErrorsHaveStackTraces()
        {
            Context context = new Context();
            ListValue stacks = new ListValue(new List<IValue>());
            context.Add("stacks", stacks);
            ScriptException uncaught = Assert.Throws<ScriptException>(() => Interpreter.Run(program, context));

            string[] expected =
            {
                "RangeError: negative: -1\n    at check (line 3, column 40)\n    at run (line 10, column 21)\n    at <program> (line 16, column 14)",
                "TypeError: Cannot read properties of null (reading 'name')\n    at lookup\n    at <program> (line 17, column 17)",
                "ReferenceError: Cannot access 'Thing' before initialization",
                "Error: in constructor\n    at Thing (line 19, column 46)\n    at <program> (line 20, column 11)",
                "Error: top\n    at <program> (line 21, column 18)",
                "replaced",
            };
            Assert.Equal(expected, stacks.Iterate().Select(item => item.ToString()).ToArray());

            // An error that reaches the host carries the script's stack trace too.
            Assert.Equal("RangeError: negative: -1\n    at check (line 3, column 40)\n    at run (line 10, column 21)\n    at <program> (line 25, column 8)", uncaught.ScriptStackTrace);
            Assert.Null(new ScriptException(new StringValue("not an error")).ScriptStackTrace);
        }

        [Fact]
        public void CaughtErrorsDontLeaveFramesBehind()
        {
            // Each failed call is caught; the stack of the last error must only show where it was made.
            string stack = Interpreter.Run(@"{
    function fail() { throw Error(""x""); }
    for (var i = 0; i < 100; i++) { try { fail(); } catch (e) {} }
    Promise.reject(Error(""handled"")).catch(() => {});
    return Error(""last"").stack;
}").ToString()!;
            Assert.Equal("Error: last\n    at <program> (line 5, column 17)", stack);
        }

        [Fact]
        public void FailedExpressionDoesNotLeaveFramesBehind()
        {
            Assert.ThrowsAny<Exception>(() => Interpreter.Evaluate("\"aaa\".replaceAll(/a/, \"b\")"));
            string stack = Interpreter.Evaluate("Error(\"next\").stack").ToString()!;
            Assert.Equal("Error: next\n    at <program> (line 1, column 6)", stack);
        }

        [Theory]
        [InlineData("1e3", "1000")]
        [InlineData("2.5e-3", "0.0025")]
        [InlineData("1E+2", "100")]
        [InlineData(".5e1", "5")]
        [InlineData("0xFF", "255")]
        [InlineData("0b1010", "10")]
        [InlineData("0o17", "15")]
        [InlineData("0XfF", "255")]
        [InlineData("1_000_000", "1000000")]
        [InlineData("0xFF_FF", "65535")]
        [InlineData("1_0.5_0", "10.5")]
        [InlineData("0xFFFFFFFFFFFFFFFF", "18446744073709552000")]
        [InlineData("typeof 0x10", "number")]
        public void ReadsNumericLiterals(string source, string expected) =>
            Assert.Equal(expected, Interpreter.Evaluate(source).ToString());

        [Theory]
        [InlineData("1__0")]
        [InlineData("1_")]
        [InlineData("_1")]
        [InlineData("0x")]
        [InlineData("0b2")]
        [InlineData("0o8")]
        [InlineData("1e")]
        [InlineData("1n.5")]
        public void RejectsMalformedNumericLiterals(string source)
        {
            Exception exception = Record.Exception(() => Interpreter.Evaluate(source));
            // _1 is a name, not a number, so it parses, and reading it is a ReferenceError.
            Assert.True(exception is ParseException || source == "_1" && exception is ScriptException, $"{source}: {exception?.Message}");
        }
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Exceptions (throw, try/catch/finally) and Error objects.</summary>
    public class ErrorTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            ("Error(\"boom\")", "Error: boom"),
            ("Error(\"boom\").message", "boom"),
            ("Error(\"boom\").name", "Error"),
            ("Error()", "Error"),
            ("Error().message == \"\"", "true"),
            ("Error(42).message", "42"),
            ("TypeError(\"bad\").name", "TypeError"),
            ("RangeError(\"r\").toString()", "RangeError: r"),
            ("SyntaxError(\"s\")", "SyntaxError: s"),
            ("ReferenceError(\"x\")", "ReferenceError: x"),
            ("EvalError(\"e\").name", "EvalError"),
            ("URIError(\"u\").name", "URIError"),
            ("\"Caught: \" + Error(\"x\")", "Caught: Error: x"),
            ("[Error(\"a\"), TypeError()]", "[Error: a, TypeError]"),
            ("Error(\"x\", {cause: 5}).cause", "5"),
            ("Error(\"x\").cause", "undefined"),
            ("Error(\"x\", {}).cause", "undefined"),
            ("Error(\"x\").stack", "Error: x\n    at <program> (line 1, column 6)"),
            ("JSON.stringify(Error(\"x\"))", "{}"),
            ("Object.keys(Error(\"x\"))", "[]"),
            ("Object.hasOwn(Error(\"x\"), \"message\")", "true"),
            ("Object.hasOwn(Error(), \"message\")", "false"),
            ("Object.hasOwn(Error(\"x\"), \"name\")", "false"),
            ("Error(\"a\") == Error(\"a\")", "false"),
            ("Error", "function Error() { [native code] }"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ try { throw \"oops\"; } catch (e) { return e; } }","oops"),
            ("{ try { throw {message: \"bad\", code: 7}; } catch (e) { return e.code; } }","7"),
            ("{ try { throw 42; } catch (e) { return e + 1; } }","43"),
            ("{ try { return 1; } catch (e) { return 2; } }","1"),
            ("{ var r = 0; try { r = 1; } catch (e) { r = 2; } return r; }","1"),
            ("{ try { missing = 1; } catch (e) { return [e.name, e.message]; } }","[\"ReferenceError\", \"missing is not defined\"]"),
            ("{ try { [].reduce(function(a, b) { return a; }); } catch (e) { return e.message; } }","reduce of an empty list with no initial value"),
            ("{ var f = function() { throw \"deep\"; }; var g = function() { f(); return 1; }; try { g(); } catch (e) { return e; } }","deep"),
            ("{ try { [1, 2].map(function(x) { if (x == 2) throw x; return x; }); } catch (e) { return e; } }","2"),
            ("{ try { try { throw 1; } catch (e) { throw e + 1; } } catch (e) { return e; } }","2"),
            ("{ try { try { throw 1; } finally { } } catch (e) { return e; } }","1"),
            ("{ try { throw 1; } catch { return \"caught\"; } }","caught"),
            ("{ var log = []; try { log.push(\"try\"); } finally { log.push(\"finally\"); } return log; }","[\"try\", \"finally\"]"),
            ("{ var log = []; var f = function() { try { return \"t\"; } finally { log.push(\"f\"); } }; return [f(), log]; }","[\"t\", [\"f\"]]"),
            ("{ var f = function() { try { return 1; } finally { return 2; } }; return f(); }","2"),
            ("{ var f = function() { try { throw \"x\"; } finally { return \"swallowed\"; } }; return f(); }","swallowed"),
            ("{ try { try { throw \"first\"; } finally { throw \"second\"; } } catch (e) { return e; } }","second"),
            ("{ var log = []; try { try { throw 1; } catch (e) { log.push(\"catch\"); throw 2; } finally { log.push(\"finally\"); } } catch (e) { log.push(e); } return log; }","[\"catch\", \"finally\", 2]"),
            ("{ var n = 0; for (var i = 0; i < 5; i += 1) { try { if (i == 2) break; } finally { n += 1; } } return n; }","3"),
            ("{ var n = 0; for (var i = 0; i < 3; i += 1) { try { continue; } finally { n += 1; } } return n; }","3"),
            ("{ try { throw 1; } catch (e) { } return e; }", "ERROR e is not defined"),
            ("{ throw \"uncaught\"; }","ERROR uncaught"),
            ("{ throw {message: \"as error\"}; }","ERROR as error"),
            ("{ var throwable = 1; var tryHard = 2; var catcher = 3; return throwable + tryHard + catcher; }","6"),
            ("{ try { } }","ERROR Not complete"),
            ("{ throw; }","ERROR Not complete"),
            ("{ try { throw Error(\"boom\"); } catch (e) { return [e.name, e.message]; } }", "[\"Error\", \"boom\"]"),
            ("{ try { throw RangeError(\"r\"); } catch (e) { return e.name == \"RangeError\" ? \"range\" : \"other\"; } }", "range"),
            ("{ function ValidationError(message) { var e = Error(message); e.name = \"ValidationError\"; return e; } try { throw ValidationError(\"bad input\"); } catch (e) { return e.toString(); } }", "ValidationError: bad input"),
            ("{ var e = Error(\"a\"); e.message = \"b\"; return e.toString(); }", "Error: b"),
            ("{ var e = Error(\"x\"); e.code = 42; return [JSON.stringify(e), Object.keys(e), e.code]; }", "[\"{\\\"code\\\":42}\", [\"code\"], 42]"),
            ("{ var e = Error(\"x\"); e.code = 42; e.code = undefined; return Object.keys(e); }", "[]"),
            ("{ try { try { throw Error(\"inner\"); } catch (e) { throw Error(\"outer\", {cause: e}); } } catch (e) { return [e.message, e.cause.message]; } }", "[\"outer\", \"inner\"]"),
            ("{ try { missing = 1; } catch (e) { return e.toString(); } }", "ReferenceError: missing is not defined"),
            ("{ try { null.x(); } catch (e) { return e.name; } }", "TypeError"),
            ("{ throw TypeError(\"nope\"); }", "ERROR nope"),
            ("{ throw Error(); }", "ERROR Error"),
            ("{ var Error = 1; return Error; }", "1"),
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
        public void UncaughtThrowReachesHostWithValue()
        {
            ScriptException exception = Assert.Throws<ScriptException>(() =>
                Parser.Parse<Block>("{ throw {message: \"boom\", code: 3}; }").Run(new Context()));

            Assert.Equal("boom", exception.Message);
            Assert.Equal(new IntegerValue(3), exception.Value[new StringValue("code")]);
        }

        [Fact]
        public void CatchesDotNetExceptions()
        {
            Context context = new Context();
            context.Add("list", ValueWrapper.Wrap(new List<int>()));

            Parser.Parse<Block>("{ try { list.RemoveAt(5); } catch (e) { return e.name; } }").Run(context);

            Assert.Equal(new StringValue("ArgumentOutOfRangeException"), context.Return);
        }

        [Fact]
        public void UncaughtErrorReachesHost()
        {
            ScriptException exception = Assert.Throws<ScriptException>(() => Interpreter.Run("{ throw RangeError(\"too big\"); }"));

            Assert.Equal("too big", exception.Message);
            ErrorValue error = Assert.IsType<ErrorValue>(exception.Value);
            Assert.Equal("RangeError", error.Name);
            Assert.Null(exception.InnerException);
        }

        [Fact]
        public void RethrownDotNetExceptionKeepsOriginal()
        {
            Context context = new Context();
            context.Add("list", ValueWrapper.Wrap(new List<int>()));

            ScriptException exception = Assert.Throws<ScriptException>(() =>
                Interpreter.Run("{ try { list.RemoveAt(5); } catch (e) { throw e; } }", context));

            Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);
            Assert.Equal("ArgumentOutOfRangeException", Assert.IsType<ErrorValue>(exception.Value).Name);
        }
    }
}

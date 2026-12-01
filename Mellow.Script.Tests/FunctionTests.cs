using Mellow.Compilers;
using Mellow.Script.External;
using Mellow.Script.Values;
using System.Text;
using static Mellow.Script.Tests.ScriptRunner;

namespace Mellow.Script.Tests
{
    /// <summary>Functions: the recursion limit, hoisting, closures and this.</summary>
    public class FunctionTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var f = function(n) { return n == 0 ? 0 : 1 + f(n - 1); }; try { return f(1000000); } catch (e) { return [e.name, e.message]; } }", "[\"RangeError\", \"Maximum call stack size exceeded\"]"),
            ("{ var f = function(n) { return n == 0 ? 0 : 1 + f(n - 1); }; try { f(1000000); } catch (e) { } return f(500); }", "500"),
            ("{ var f = function(n) { return [n].map(function(x) { return f(x + 1); })[0]; }; try { f(0); } catch (e) { return e.name; } }", "RangeError"),
            ("{ var o = { loop: function() { return this.loop(); } }; try { o.loop(); } catch (e) { return e.message; } }", "Maximum call stack size exceeded"),
            ("{ var f = function(n) { return n == 0 ? 0 : 1 + f(n - 1); }; return f(1000); }", "1000"),
            ("{ return f(); function f() { return 1; } }", "1"),
            ("{ return isEven(10); function isEven(n) { return n == 0 ? true : isOdd(n - 1); } function isOdd(n) { return n == 0 ? false : isEven(n - 1); } }", "true"),
            ("{ var r = 0; { r = g(); function g() { return 5; } } return r; }", "5"),
            ("{ { function h() { return 1; } } return h; }", "undefined"),
            ("{ function get() { return x; } var x = 5; return get(); }", "5"),
            ("{ var outer = function() { return inner(); function inner() { return 7; } }; return outer(); }", "7"),
            ("{ function d() { } function d() { } }", "ERROR d already declared"),
            ("{ var fs = []; for (var i = 0; i < 3; i += 1) { fs.push(function() { return i; }); } return fs.map(function(f) { return f(); }); }", "[3, 3, 3]"),
            ("{ var fs = []; for (var i = 0; i < 3; i += 1) { fs.push((function(j) { return function() { return j; }; })(i)); } return fs.map(function(f) { return f(); }); }", "[0, 1, 2]"),
            ("{ var o = { name: \"o\", f: function() { return this; } }; var g = o.f; return [o.f() === o, g()]; }", "[true, undefined]"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Fact]
        public void UncaughtRunawayRecursionReachesHostAsRangeError()
        {
            ScriptException exception = Assert.Throws<ScriptException>(() =>
                Interpreter.Run("{ var f = function() { return f(); }; return f(); }"));

            Assert.Equal("Maximum call stack size exceeded", exception.Message);
            Assert.Equal("RangeError", Assert.IsType<ErrorValue>(exception.Value).Name);
        }

        [Fact]
        public void RecursionLimitAdaptsToSmallThreadStacks()
        {
            // The guard checks the remaining stack rather than counting calls, so a host thread with a small stack is
            // protected too. Before the guard, this crashed the test process.
            string? outcome = null;
            Thread thread = new Thread(() =>
            {
                try { outcome = Interpreter.Run("{ var f = function(n) { return 1 + f(n + 1); }; return f(0); }").ToString(); }
                catch (ScriptException exception) { outcome = exception.Message; }
            }, 256 * 1024);
            thread.Start();
            thread.Join();

            Assert.Equal("Maximum call stack size exceeded", outcome);
        }
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Functions: the recursion limit, hoisting, closures, this, rest parameters and arguments.</summary>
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
            ("{ { function h() { return 1; } } return h; }", "ERROR h is not defined"),
            ("{ function get() { return x; } var x = 5; return get(); }", "5"),
            ("{ var outer = function() { return inner(); function inner() { return 7; } }; return outer(); }", "7"),
            ("{ function d() { } function d() { } }", "ERROR d already declared"),
            ("{ var fs = []; for (var i = 0; i < 3; i += 1) { fs.push(function() { return i; }); } return fs.map(function(f) { return f(); }); }", "[3, 3, 3]"),
            ("{ var fs = []; for (var i = 0; i < 3; i += 1) { fs.push((function(j) { return function() { return j; }; })(i)); } return fs.map(function(f) { return f(); }); }", "[0, 1, 2]"),
            ("{ var o = { name: \"o\", f: function() { return this; } }; var g = o.f; return [o.f() === o, g()]; }", "[true, undefined]"),
            // Rest parameters collect the arguments after the named ones into a list, empty when there are none.
            ("{ var f = function(a, ...rest) { return [a, rest]; }; return [f(), f(1), f(1, 2), f(1, 2, 3)]; }", "[[undefined, []], [1, []], [1, [2]], [1, [2, 3]]]"),
            ("{ function sum(...xs) { return xs.reduce(function(t, x) { return t + x; }, 0); } return [sum(), sum(5), sum(1, 2, 3)]; }", "[0, 5, 6]"),
            ("{ var f = function(a, b, ...c) { return [a, b, c]; }; return f(1); }", "[1, undefined, []]"),
            ("{ var f = function(... r) { return r; }; return f(1, [2]); }", "[1, [2]]"),
            ("{ var f = function(...r) { r.push(9); return r; }; return [f(), f()]; }", "[[9], [9]]"),
            ("{ var f = function(...r) { return r; }; var list = [1, 2]; return f(list)[0] === list; }", "true"),
            ("{ var tag = function(strings, ...values) { return values; }; return tag`a${1}b${2}c${3}`; }", "[1, 2, 3]"),
            ("{ var o = {v: 1, f: function(...r) { return [this.v, r]; }}; return o.f(2, 3); }", "[1, [2, 3]]"),
            // Every argument is also in arguments, unless a parameter is called arguments.
            ("{ var f = function(a, ...r) { return arguments; }; return f(1, 2, 3); }", "[1, 2, 3]"),
            ("{ var f = function(...arguments) { return arguments; }; return f(1, 2); }", "[1, 2]"),
            ("{ var f = function(a, ...arguments) { return arguments; }; return f(1, 2); }", "[2]"),
            ("{ var f = function(arguments) { return arguments; }; return f(5, 6); }", "5"),
            ("{ function f(x, arguments) { return arguments; } return f(1, 2); }", "2"),
            // The rest parameter must be last, with no trailing comma, and there can only be one.
            ("{ var f = function(...r, a) { }; }", "ERROR Not complete"),
            ("{ var f = function(a, ...r,) { }; }", "ERROR Not complete"),
            ("{ var f = function(...a, ...b) { }; }", "ERROR Not complete"),
            ("{ var f = function(...) { }; }", "ERROR Not complete"),
            ("{ var f = function(.. r) { }; }", "ERROR Not complete"),
            ("{ function f(a ...r) { } }", "ERROR Not complete"),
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

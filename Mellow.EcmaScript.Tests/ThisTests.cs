using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// <c>this</c> in an unbound call, <c>arguments</c>, a function without <c>return</c>, and members not being
    /// visible as bare names in methods: as in JavaScript's strict mode.
    /// </summary>
    public class ThisTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // An unbound call gets this = undefined, not the this of the code around it.
            ("{ function h() { return this; } return h(); }", "undefined"),
            ("{ var o = {n: 1, f: function() { function g() { return this; } return [typeof g(), this.n]; }}; return o.f(); }", "[\"undefined\", 1]"),
            ("{ var o = {n: 1, f: function() { return this.n; }}; var m = o.f; try { return m(); } catch (e) { return e.name; } }", "TypeError"),
            ("{ class A { m() { return this; } } var f = new A().m; return f(); }", "undefined"),
            ("{ var o = {f() { return typeof this; }}; return [o.f(), (0, o.f)()]; }", "[\"object\", \"undefined\"]"),
            ("{ return [1].map(function() { return this; }); }", "[undefined]"),
            ("{ return [1].map(function() { return this; }, \"t\"); }", "[\"t\"]"),
            ("{ function f() { return this; } return f.call(5); }", "5"),
            ("{ function f() { return this; } return f.call(); }", "undefined"),
            ("{ var o = {f() { return () => this; }}; return o.f()() === o; }", "true"),
            ("{ var o = {f() { var g = function() { return this; }; return g(); }}; return o.f(); }", "undefined"),
            ("{ return this; }", "undefined"),

            // arguments holds every argument.
            ("{ function f() { return arguments.length; } return f(1, 2, 3); }", "3"),
            ("{ function f(a) { return arguments[1]; } return f(1, 2); }", "2"),
            ("{ function f(a) { a = 5; return arguments[0]; } return f(1); }", "1"),
            ("{ function f(arguments) { return arguments; } return f(4); }", "4"),
            ("{ function args() { return typeof args; } return args(); }", "function"),

            // A function that doesn't return gives undefined.
            ("{ function f() {} return f(); }", "undefined"),
            ("{ function f() { 1 + 1; } return [f()]; }", "[undefined]"),
            ("{ function f(x) { if (x) return 1; } return [f(true), f(false)]; }", "[1, undefined]"),
            ("{ var f = function() { return; }; return f(); }", "undefined"),

            // A method sees its object's members only through this.
            ("{ var o = {n: 1, f() { return typeof n; }}; return o.f(); }", "undefined"),
            ("{ class A { x = 1; f() { try { return x; } catch (e) { return e.message; } } } return new A().f(); }", "x is not defined"),
            ("{ class A { x = 1; f() { return this.x; } } return new A().f(); }", "1"),

            // Reading a name that isn't declared is a ReferenceError, though typeof gives "undefined".
            ("{ return nowhere; }", "ERROR nowhere is not defined"),
            ("{ try { nowhere; } catch (e) { return [e.name, e.message]; } }", "[\"ReferenceError\", \"nowhere is not defined\"]"),
            ("{ return typeof nowhere; }", "undefined"),
            ("{ return typeof nowhere.x; }", "ERROR nowhere is not defined"),
            ("{ globalThis.added = 3; return added; }", "3"),
            ("{ return [typeof undefined, typeof NaN, typeof globalThis]; }", "[\"undefined\", \"number\", \"object\"]"),

            // The second argument of an array method's callback is its this.
            ("{ return [1, 2].map(function(x) { return x * this.k; }, {k: 10}); }", "[10, 20]"),
            ("{ return [1, 2, 3].filter(function(x) { return x > this.min; }, {min: 1}); }", "[2, 3]"),
            ("{ var seen = []; [1].forEach(function() { seen.push(this); }, \"t\"); return seen; }", "[\"t\"]"),
            ("{ return [1, 5, 2].findLast(function(x) { return x < this.max; }, {max: 3}); }", "2"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

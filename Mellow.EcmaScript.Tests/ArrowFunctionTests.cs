using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Arrow functions: their forms, parameters, bodies, and the <c>this</c>, <c>arguments</c> and <c>super</c> they share with the code around them.</summary>
    public class ArrowFunctionTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            ("(x => x * 2)(4)", "8"),
            ("((a, b) => a + b)(2, 3)", "5"),
            ("(() => 7)()", "7"),
            ("((a, b = a * 10) => [a, b])(1)", "[1, 10]"),
            ("((...xs) => xs.length)(1, 2, 3)", "3"),
            ("((a, ...rest) => rest)(1, 2, 3)", "[2, 3]"),
            ("(({name, age = 30}) => name + age)({name: \"Ann\"})", "Ann30"),
            ("(([a, b]) => b)([1, 2])", "2"),
            ("(x => { var y = x + 1; return y * 2; })(3)", "8"),
            ("(x => { x + 1; })(3)", "undefined"),
            ("(() => {})()", "undefined"),
            ("(() => { })()", "undefined"),
            ("(() => ({}))()", "{}"),
            ("(() => ({a: 1}))()", "{a: 1}"),
            ("(() => [1, 2])()", "[1, 2]"),
            ("(x => y => x + y)(1)(2)", "3"),
            ("(x => (y => x * y))(3)(4)", "12"),
            ("[1, 2, 3].map(x => x * x)", "[1, 4, 9]"),
            ("[1, 2, 3, 4].filter(x => x % 2 == 0)", "[2, 4]"),
            ("[3, 1, 2].sort((a, b) => a - b)", "[1, 2, 3]"),
            ("[1, 2, 3].reduce((sum, x) => sum + x, 0)", "6"),
            ("(x => x ? \"yes\" : \"no\")(1)", "yes"),
            ("(x => x = 5)(1)", "5"),
            ("typeof (x => x)", "function"),
            ("(x => x).name", ""),
            ("(() => 1, 2)", "2"),
            ("((x) => x)(9)", "9"),
            ("(x=>x+1)(1)", "2"),
            ("((a, b) => (a, b))(1, 2)", "2"),
            ("(() => \"a\" + `b${1 + 1}`)()", "ab2"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ const double = x => x * 2; return double(21); }", "42"),
            ("{ const f = () => 1; return f.name; }", "f"),
            ("{ let f; f = () => 1; return f.name; }", ""),
            ("{ var add = (a, b) => { return a + b; }; return add(1, 2); }", "3"),
            ("{ var f = x => x; return f(); }", "undefined"),

            // this, arguments and super come from where the arrow function was written.
            ("{ var o = {n: 1, get: function() { return [1, 2].map(x => x + this.n); }}; return o.get(); }", "[2, 3]"),
            ("{ var o = {n: 5, f: function() { var g = () => () => this.n; return g()(); }}; return o.f(); }", "5"),
            ("{ var arrow = () => this; var o = {arrow}; return o.arrow() === o; }", "false"),
            ("{ function outer() { var inner = () => arguments.length; return inner(9, 9, 9); } return outer(1); }", "1"),
            ("{ var f = (a, b) => typeof arguments; return f(1); }", "undefined"),
            ("{ var f = (...arguments) => arguments; return f(1, 2); }", "[1, 2]"),
            ("{ class A { hi() { return \"A\"; } } class B extends A { hi() { var f = () => super.hi(); return f() + \"B\"; } } return new B().hi(); }", "AB"),
            ("{ class A { constructor(x) { this.x = x; } } class B extends A { constructor() { var init = () => super(5); init(); } } return new B().x; }", "5"),

            // Closures and recursion
            ("{ var counter = () => { var n = 0; return () => ++n; }; var c = counter(); c(); c(); return c(); }", "3"),
            ("{ const fact = n => n <= 1 ? 1 : n * fact(n - 1); return fact(5); }", "120"),
            ("{ var fs = []; for (let i = 0; i < 3; i++) fs.push(() => i); return fs.map(f => f()); }", "[0, 1, 2]"),

            // Arrow functions aren't constructors.
            ("{ var F = () => {}; return new F(); }", "ERROR F is not a constructor"),
            ("{ const F = () => {}; return new F(); }", "ERROR F is not a constructor"),
            ("{ var F = () => {}; return {} instanceof F; }", "ERROR F has no prototype, so it can't be used with instanceof"),
        };

        private static readonly string[] invalid =
        {
            "x =>",
            "(a, b) =>",
            "(a b) => a",
            "(1) => 1",
            "(a, ...b, c) => a",
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);
        public static IEnumerable<object[]> Programs => Cases(programs);
        public static IEnumerable<object[]> Invalid => invalid.Select(source => new object[] { source });

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Theory]
        [MemberData(nameof(Invalid))]
        public void DoesNotParse(string source) => Assert.StartsWith("ERROR", Evaluate(source));
    }
}

using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Generators: <c>function*</c>, <c>yield</c> and <c>yield*</c>, <c>next</c>/<c>return</c>/<c>throw</c>, using them
    /// as iterables, and <c>yield</c> in every kind of statement and expression the resumable interpreter handles.
    /// </summary>
    public class GeneratorTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Basics
            ("{ function* g() { yield 1; yield 2; } var it = g(); return [it.next(), it.next(), it.next(), it.next()]; }",
             "[{value: 1, done: false}, {value: 2, done: false}, {value: undefined, done: true}, {value: undefined, done: true}]"),
            ("{ function* g() { yield 1; return 9; } var it = g(); it.next(); return it.next(); }", "{value: 9, done: true}"),
            ("{ function* g() {} return g().next(); }", "{value: undefined, done: true}"),
            ("{ function* g() { yield; } return g().next(); }", "{value: undefined, done: false}"),
            ("{ function* g() { yield 1; } return [typeof g, typeof g(), g()]; }", "[\"function\", \"object\", [object Generator]]"),
            ("{ function* g() { yield 1; } return g; }", "function* g() { ... }"),
            ("{ var log = []; function* g() { log.push(\"started\"); yield 1; } var it = g(); log.push(\"created\"); it.next(); return log; }", "[\"created\", \"started\"]"),
            ("{ function* g(a, b = a * 2) { yield a; yield b; } return [...g(1)]; }", "[1, 2]"),
            ("{ function* g() { var x = yield 1; var y = yield x + 1; return x + y; } var it = g(); return [it.next(\"ignored\").value, it.next(10).value, it.next(20).value]; }", "[1, 11, 30]"),
            ("{ const g = function*() { yield \"anon\"; }; return [g.name, g().next().value]; }", "[\"g\", \"anon\"]"),
            ("{ function* g() { yield this.n; } var o = {n: 4, g}; return o.g().next().value; }", "4"),
            ("{ function* g() { yield arguments.length; } return g(1, 2, 3).next().value; }", "3"),
            ("{ function* g() { yield 1 + 2 * 3; } return g().next().value; }", "7"),
            ("{ function* g() { yield yield 1; } var it = g(); it.next(); return it.next(5).value; }", "5"),

            // As iterables
            ("{ function* range(n) { for (let i = 0; i < n; i++) yield i; } var r = []; for (const x of range(4)) r.push(x); return r; }", "[0, 1, 2, 3]"),
            ("{ function* g() { yield 1; yield 2; yield 3; } return [...g()]; }", "[1, 2, 3]"),
            ("{ function* g() { yield 1; yield 2; yield 3; } var [a, , c] = g(); return [a, c]; }", "[1, 3]"),
            ("{ function* g() { yield 1; yield 2; } return Math.max(...g()); }", "2"),
            ("{ function* g() { yield [\"a\", 1]; yield [\"b\", 2]; } return Map(g()); }", "Map(2) {\"a\" => 1, \"b\" => 2}"),
            ("{ function* g() { yield 1; yield 1; yield 2; } return new Set(g()); }", "Set(2) {1, 2}"),
            ("{ function* naturals() { let n = 0; while (true) yield n++; } var r = []; for (var n of naturals()) { if (n == 3) break; r.push(n); } return r; }", "[0, 1, 2]"),
            ("{ function* naturals() { let n = 0; while (true) yield n++; } var [a, b] = naturals(); return [a, b]; }", "[0, 1]"),
            ("{ function* g() { yield 1; } var it = g(); var r = [...it, ...it]; return r; }", "[1]"),

            // Stopping a loop early runs the generator's finally blocks.
            ("{ var log = []; function* g() { try { yield 1; yield 2; } finally { log.push(\"cleanup\"); } } for (var x of g()) { log.push(x); break; } return log; }", "[1, \"cleanup\"]"),
            ("{ var log = []; function* g() { try { yield 1; } finally { log.push(\"cleanup\"); } } var [x] = g(); log.push(x); return log; }", "[\"cleanup\", 1]"),
            ("{ var log = []; function* g() { try { yield 1; } finally { log.push(\"cleanup\"); } } try { for (var x of g()) throw \"stop\"; } catch (e) { log.push(e); } return log; }", "[\"cleanup\", \"stop\"]"),

            // return() and throw()
            ("{ function* g() { yield 1; yield 2; } var it = g(); it.next(); return [it.return(7), it.next()]; }", "[{value: 7, done: true}, {value: undefined, done: true}]"),
            ("{ function* g() { try { yield 1; } finally { yield \"cleaning\"; } } var it = g(); it.next(); return [it.return(7), it.next()]; }", "[{value: \"cleaning\", done: false}, {value: 7, done: true}]"),
            ("{ function* g() { try { yield 1; } finally { return \"overridden\"; } } var it = g(); it.next(); return it.return(7); }", "{value: \"overridden\", done: true}"),
            ("{ function* g() { try { yield 1; } catch (e) { return \"not caught\"; } } var it = g(); it.next(); return it.return(7); }", "{value: 7, done: true}"),
            ("{ function* g() { yield 1; } var it = g(); return [it.return(5), it.next()]; }", "[{value: 5, done: true}, {value: undefined, done: true}]"),
            ("{ function* g() { try { yield 1; } catch (e) { yield \"caught \" + e; } } var it = g(); it.next(); return it.throw(\"boom\"); }", "{value: \"caught boom\", done: false}"),
            ("{ function* g() { yield 1; } var it = g(); it.next(); it.throw(Error(\"uncaught\")); }", "ERROR uncaught"),
            ("{ function* g() { yield 1; } var it = g(); try { it.throw(\"early\"); } catch (e) { return [e, it.next()]; } }", "[\"early\", {value: undefined, done: true}]"),
            ("{ function* g() { throw Error(\"inside\"); } var it = g(); try { it.next(); } catch (e) { return [e.message, it.next()]; } }", "[\"inside\", {value: undefined, done: true}]"),
            ("{ function* g() { var it2 = yield 1; it2.next(); } var it = g(); it.next(); it.next(it); }", "ERROR Generator is already running"),

            // yield*
            ("{ function* inner() { yield 1; yield 2; return \"inner done\"; } function* outer() { var r = yield* inner(); yield r; } return [...outer()]; }", "[1, 2, \"inner done\"]"),
            ("{ function* g() { yield* [1, 2]; yield* \"ab\"; yield* Set([3]); } return [...g()]; }", "[1, 2, \"a\", \"b\", 3]"),
            ("{ function* inner() { var x = yield 1; yield x * 2; } function* outer() { yield* inner(); } var it = outer(); it.next(); return it.next(21).value; }", "42"),
            ("{ function* inner() { try { yield 1; } catch (e) { yield \"inner caught \" + e; } } function* outer() { yield* inner(); } var it = outer(); it.next(); return it.throw(\"x\").value; }", "inner caught x"),
            ("{ var log = []; function* inner() { try { yield 1; } finally { log.push(\"inner finally\"); } } function* outer() { try { yield* inner(); } finally { log.push(\"outer finally\"); } } var it = outer(); it.next(); return [it.return(3), log]; }", "[{value: 3, done: true}, [\"inner finally\", \"outer finally\"]]"),
            ("{ function* tree(t) { if (t == null) return; yield* tree(t.left); yield t.value; yield* tree(t.right); } var t = {value: 2, left: {value: 1}, right: {value: 3}}; return [...tree(t)]; }", "[1, 2, 3]"),
            ("{ function* g() { yield* 5; } g().next(); }", "ERROR 5 is not iterable, so it can't be delegated to with yield*"),

            // yield in each kind of statement
            ("{ function* g() { if (yield \"cond\") yield \"then\"; else yield \"else\"; } var it = g(); return [it.next().value, it.next(false).value]; }", "[\"cond\", \"else\"]"),
            ("{ function* g() { var i = 0; while (i < 3) { yield i; i++; } } return [...g()]; }", "[0, 1, 2]"),
            ("{ function* g() { var i = 0; do { yield i++; } while (i < 2); } return [...g()]; }", "[0, 1]"),
            ("{ function* g() { for (var i = 0; i < 6; i++) { if (i % 2) continue; if (i == 4) break; yield i; } } return [...g()]; }", "[0, 2]"),
            ("{ function* g() { outer: for (var i = 0; i < 3; i++) for (var j = 0; j < 3; j++) { if (j == 1) continue outer; yield [i, j]; } } return [...g()]; }", "[[0, 0], [1, 0], [2, 0]]"),
            ("{ function* g() { for (const k in {a: 1, b: 2}) yield k; } return [...g()]; }", "[\"a\", \"b\"]"),
            ("{ function* g(x) { switch (x) { case 1: yield \"one\"; case 2: yield \"two\"; break; default: yield \"other\"; } } return [[...g(1)], [...g(3)]]; }", "[[\"one\", \"two\"], [\"other\"]]"),
            ("{ function* g() { try { yield 1; throw Error(\"x\"); } catch (e) { yield e.message; } finally { yield \"finally\"; } } return [...g()]; }", "[1, \"x\", \"finally\"]"),
            ("{ function* g() { block: { yield 1; break block; } yield 2; } return [...g()]; }", "[1, 2]"),
            ("{ function* g() { let fs = []; for (let i = 0; i < 2; i++) { yield i; fs.push(() => i); } yield fs.map(f => f()); } return [...g()]; }", "[0, 1, [0, 1]]"),
            ("{ function* g() { const [a, b] = yield \"pair?\"; yield a + b; } var it = g(); it.next(); return it.next([1, 2]).value; }", "3"),
            ("{ function* g() { return yield 1; } var it = g(); it.next(); return it.next(\"back\"); }", "{value: \"back\", done: true}"),
            ("{ function* g() { throw yield 1; } var it = g(); it.next(); it.next(Error(\"thrown back\")); }", "ERROR thrown back"),

            // yield in each kind of expression
            ("{ function* g() { var o = {}; o.x = yield 1; o[\"y\"] = yield 2; return o; } var it = g(); it.next(); it.next(\"a\"); return it.next(\"b\").value; }", "{x: \"a\", y: \"b\"}"),
            ("{ function* g() { var n = 1; n += yield; n *= yield; return n; } var it = g(); it.next(); it.next(2); return it.next(5).value; }", "15"),
            ("{ function* g() { var n = 0; n ||= yield \"asked\"; n &&= yield \"again\"; return n; } var it = g(); it.next(); it.next(3); return it.next(4).value; }", "4"),
            ("{ function* g() { return [yield 1, yield 2]; } var it = g(); it.next(); it.next(\"a\"); return it.next(\"b\").value; }", "[\"a\", \"b\"]"),
            ("{ function* g() { return {a: yield 1, [yield 2]: 3, ...(yield 4)}; } var it = g(); it.next(); it.next(\"x\"); it.next(\"k\"); return it.next({z: 9}).value; }", "{a: \"x\", k: 3, z: 9}"),
            ("{ function* g() { return `got ${yield 1} and ${yield 2}`; } var it = g(); it.next(); it.next(\"a\"); return it.next(\"b\").value; }", "got a and b"),
            ("{ function* g() { return Math.max(yield 1, ...(yield 2)); } var it = g(); it.next(); it.next(5); return it.next([7, 3]).value; }", "7"),
            ("{ function* g() { return (yield 1) ? \"yes\" : \"no\"; } var it = g(); it.next(); return it.next(0).value; }", "no"),
            ("{ var log = []; function* g() { return (yield 1) || log.push(\"evaluated\"); } var it = g(); it.next(); it.next(true); return log; }", "[]"),
            ("{ function* g() { return (yield 1)?.name; } var it = g(); it.next(); return [it.next(null).value]; }", "[undefined]"),
            ("{ function* g() { var o = {f(x) { return x * 2; }}; return o.f(yield 1); } var it = g(); it.next(); return it.next(4).value; }", "8"),
            ("{ function* g() { return (yield 1).toUpperCase(); } var it = g(); it.next(); return it.next(\"up\").value; }", "UP"),
            ("{ function* g() { return -(yield 1) + typeof (yield 2); } var it = g(); it.next(); it.next(5); return it.next(\"s\").value; }", "-5string"),
            ("{ function* g() { class P { constructor(x) { this.x = x; } } return new P(yield 1); } var it = g(); it.next(); return it.next(3).value; }", "P {x: 3}"),
            ("{ function* g() { var x = 0; return (x = yield 1, x + 1); } var it = g(); it.next(); return it.next(9).value; }", "10"),
            ("{ function* g() { var x = 0; x++; yield x; } return g().next().value; }", "1"),

            // A value read before the yield is read before it pauses, as in JavaScript.
            ("{ var total = 1; function* g() { total += yield; return total; } var it = g(); it.next(); total = 100; return it.next(5).value; }", "6"),

            // Methods
            ("{ class Bag { items = [1, 2]; *[\"values\"]() { yield* this.items; } } return [...new Bag().values()]; }", "[1, 2]"),
            ("{ class Range { static *upTo(n) { for (var i = 1; i <= n; i++) yield i; } } return [...Range.upTo(3)]; }", "[1, 2, 3]"),
            ("{ var o = {*g() { yield \"m\"; }}; return [o.g().next().value, o.g.name]; }", "[\"m\", \"g\"]"),
            ("{ class A { *constructor() {} } }", "ERROR A class constructor can't be a generator or async method"),

            // The README's example
            ("{ function* range(start, end, step = 1) { for (let i = start; i < end; i += step) yield i; } var r = [...range(0, 10, 3)]; " +
             "function* naturals() { let n = 0; while (true) yield n++; } const [a, b, c] = naturals(); " +
             "function* conversation() { const name = yield \"What's your name?\"; yield `Hello, ${name}!`; } const talk = conversation(); " +
             "return [r, a, b, c, talk.next().value, talk.next(\"Ann\").value]; }",
             "[[0, 3, 6, 9], 0, 1, 2, \"What's your name?\", \"Hello, Ann!\"]"),

            // Misuse
            ("{ function* g() {} new g(); }", "ERROR g is not a constructor"),
            ("{ function f() { yield 1; } f(); }", "ERROR yield is only valid in generator functions"),
            ("{ function* g() { [1].forEach(function(x) { yield x; }); } g().next(); }", "ERROR yield is only valid in generator functions"),
            ("{ function* g() { await 1; } g().next(); }", "ERROR await is only valid in async functions and at the top level of a program"),
            ("{ function* g() { var x = 0; (yield 1)++; } g().next(); }", "ERROR Not complete"),
            ("{ function* g() { var o = {a: 1}; delete o[yield \"k\"]; } var it = g(); it.next(); it.next(\"a\"); }", "ERROR yield and await aren't supported inside delete"),
            ("{ var it = {next: 1}; return it.next; }", "1"),
        };

        private static readonly string[] invalid =
        {
            "var yield = 1;",
            "var await = 1;",
            "function* g() { yield* ; }",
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

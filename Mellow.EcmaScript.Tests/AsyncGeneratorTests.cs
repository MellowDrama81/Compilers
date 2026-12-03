using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Async generators, <c>for await</c> and <c>Symbol.asyncIterator</c>.</summary>
    public class AsyncGeneratorTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // The forms
            ("{ async function* g() { yield 1; yield 2; } var out = []; for await (const x of g()) out.push(x); return out; }", "[1, 2]"),
            ("{ var g = async function* () { yield 1; }; var out = []; for await (const x of g()) out.push(x); return out; }", "[1]"),
            ("{ var g = async function* named() { yield named.name; }; return (await g().next()).value; }", "named"),
            ("{ var o = { async *items() { yield \"o\"; } }; return (await o.items().next()).value; }", "o"),
            ("{ class C { async *items() { yield* [1, 2]; } } var out = []; for await (const v of new C().items()) out.push(v); return out; }", "[1, 2]"),
            ("{ class C { static async *items() { yield \"s\"; } } return (await C.items().next()).value; }", "s"),
            ("{ async function* g() {} return [typeof g, String(g()), String(g)]; }", "[\"function\", \"[object AsyncGenerator]\", \"async function* g() { ... }\"]"),

            // next, return and throw give promises
            ("{ async function* g() { var a = await Promise.resolve(5); yield a; yield Promise.resolve(6); return 7; } var it = g(); var r = []; for (var i = 0; i < 4; i++) r.push(await it.next()); return r; }",
                "[{value: 5, done: false}, {value: 6, done: false}, {value: 7, done: true}, {value: undefined, done: true}]"),
            ("{ async function* g() { yield 1; } return g().next() instanceof Promise; }", "true"),
            ("{ async function* g() { yield 1; } var it = g(); var p1 = it.next(), p2 = it.next(), p3 = it.next(); return [await p1, await p2, await p3]; }",
                "[{value: 1, done: false}, {value: undefined, done: true}, {value: undefined, done: true}]"),
            ("{ async function* g() { var x = yield 1; yield x * 2; } var it = g(); await it.next(); return (await it.next(21)).value; }", "42"),
            ("{ async function* g() { try { yield 1; } catch (e) { yield \"caught \" + e; } } var it = g(); await it.next(); return await it.throw(\"x\"); }", "{value: \"caught x\", done: false}"),
            ("{ async function* g() { yield 1; yield 2; } var it = g(); await it.next(); return [await it.return(9), await it.next()]; }", "[{value: 9, done: true}, {value: undefined, done: true}]"),
            ("{ async function* g() { try { yield 1; } finally { log.push(\"finally\"); } } var log = []; var it = g(); await it.next(); await it.return(); return log; }", "[\"finally\"]"),
            ("{ async function* g() { yield 1; } var it = g(); return [await it.return(Promise.resolve(3)), await it.next()]; }", "[{value: 3, done: true}, {value: undefined, done: true}]"),
            ("{ async function* g() { yield 1; } try { await g().throw(\"early\"); } catch (e) { return e; } }", "early"),
            ("{ async function* g() { return Promise.resolve(\"r\"); } return await g().next(); }", "{value: \"r\", done: true}"),

            // Errors
            ("{ async function* g() { yield Promise.reject(\"bad\"); } try { await g().next(); } catch (e) { return \"caught \" + e; } }", "caught bad"),
            ("{ async function* g() { try { yield Promise.reject(\"bad\"); } catch (e) { yield \"handled \" + e; } } return (await g().next()).value; }", "handled bad"),
            ("{ async function* g() { throw Error(\"inside\"); } var it = g(); try { await it.next(); } catch (e) { return [e.message, await it.next()]; } }", "[\"inside\", {value: undefined, done: true}]"),
            ("{ async function* g() { yield 1; } var next = g().next; try { await next.call({}); } catch (e) { return e.name; } }", "TypeError"),

            // The order things happen in
            ("{ var log = []; async function* g() { log.push(\"start\"); yield 1; } var it = g(); log.push(\"created\"); var p = it.next(); log.push(\"asked\"); await p; return log; }", "[\"created\", \"start\", \"asked\"]"),

            // for await
            ("{ var out = []; for await (const x of [Promise.resolve(1), 2, Promise.resolve(3)]) out.push(x); return out; }", "[1, 2, 3]"),
            ("{ var o = { async *[Symbol.asyncIterator]() { yield \"a\"; yield \"b\"; } }; var out = []; for await (const v of o) out.push(v); return out; }", "[\"a\", \"b\"]"),
            ("{ var it = { i: 0, [Symbol.asyncIterator]() { return this; }, next() { this.i++; return Promise.resolve({value: this.i, done: this.i > 3}); } }; var out = []; for await (const v of it) out.push(v); return out; }", "[1, 2, 3]"),
            ("{ async function* g() { try { yield 1; yield 2; } finally { log.push(\"closed\"); } } var log = []; for await (const x of g()) { log.push(x); break; } return log; }", "[1, \"closed\"]"),
            ("{ async function f() { var s = 0; for await (let v of (async function*() { yield 1; yield 2; yield 3; })()) s += v; return s; } return await f(); }", "6"),
            ("{ async function f() { for await (const x of [1, 2, 3]) { if (x == 2) return x * 10; } } return await f(); }", "20"),
            ("{ var out = []; outer: for await (const a of [1, 2]) { for (const b of [1, 2]) { if (b == 2) continue outer; out.push([a, b]); } } return out; }", "[[1, 1], [2, 1]]"),
            ("{ var x; for await (x of [7]) {} return x; }", "7"),
            ("{ for await (var v of [1, 2]) {} return v; }", "2"),
            ("{ try { for await (const x of [Promise.reject(\"no\")]) {} } catch (e) { return e; } }", "no"),
            ("{ try { for await (const x of 5) {} } catch (e) { return e.name; } }", "TypeError"),
            ("{ function f() { for await (const x of []) {} } try { f(); } catch (e) { return e.message; } }", "for await is only valid in async functions and at the top level of a program"),
            ("{ return typeof Symbol.asyncIterator; }", "symbol"),
            ("{ return String(Symbol.asyncIterator); }", "Symbol(Symbol.asyncIterator)"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

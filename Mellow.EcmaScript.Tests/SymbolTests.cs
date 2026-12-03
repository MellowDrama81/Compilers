using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Symbols: uniqueness, the registry, symbol-keyed properties and what lists them, conversions, and
    /// <c>Symbol.iterator</c>: script-defined iterables and iterators, and the iterators of built-in iterables.
    /// </summary>
    public class SymbolTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var s = Symbol(\"id\"); return [typeof s, s.description, s.toString(), String(s)]; }", "[\"symbol\", \"id\", \"Symbol(id)\", \"Symbol(id)\"]"),
            ("{ return [Symbol(\"a\") === Symbol(\"a\"), Symbol(\"a\") == Symbol(\"a\")]; }", "[false, false]"),
            ("{ var s = Symbol(); return [s === s, s.description, String(s)]; }", "[true, undefined, \"Symbol()\"]"),
            ("{ return [Symbol.for(\"app\") === Symbol.for(\"app\"), Symbol.keyFor(Symbol.for(\"app\")), Symbol.keyFor(Symbol(\"x\"))]; }", "[true, \"app\", undefined]"),
            ("{ return Symbol(\"x\") == \"Symbol(x)\"; }", "false"),
            ("{ return \"\" + Symbol(\"x\"); }", "ERROR Cannot convert a Symbol value to a string"),
            ("{ return `${Symbol(\"x\")}`; }", "ERROR Cannot convert a Symbol value to a string"),
            ("{ new Symbol(); }", "ERROR Symbol is not a constructor"),
            ("{ return !!Symbol(); }", "true"),

            // Symbol-keyed properties
            ("{ var id = Symbol(\"id\"); var o = {name: \"a\", [id]: 7}; return [o[id], o.name]; }", "[7, \"a\"]"),
            ("{ var id = Symbol(\"id\"); var o = {[id]: 7, x: 1}; return o; }", "{[Symbol(id)]: 7, x: 1}"),
            ("{ var id = Symbol(\"id\"); var o = {[id]: 7, x: 1}; return [Object.keys(o), Object.values(o), JSON.stringify(o)]; }", "[[\"x\"], [1], \"{\\\"x\\\":1}\"]"),
            ("{ var id = Symbol(\"id\"); var o = {[id]: 7, x: 1}; var r = []; for (var k in o) r.push(k); return r; }", "[\"x\"]"),
            ("{ var id = Symbol(\"id\"); var o = {[id]: 7}; return Object.getOwnPropertySymbols(o)[0] === id; }", "true"),
            ("{ var id = Symbol(\"id\"); var o = {[id]: 7}; return {...o}[id]; }", "7"),
            ("{ var id = Symbol(\"id\"); var o = {}; o[id] = 1; return [id in o, Symbol(\"id\") in o]; }", "[true, false]"),
            ("{ var key = Symbol(\"k\"); var m = Map([[key, \"v\"]]); return m.get(key); }", "v"),
            ("{ const secret = Symbol(\"secret\"); class A { [secret]() { return \"hidden\"; } } return [new A()[secret](), A.prototype[secret].name]; }", "[\"hidden\", \"[secret]\"]"),

            // Script-defined iterables
            ("{ var range = {from: 1, to: 3, [Symbol.iterator]() { var n = this.from, to = this.to; return {next() { return n <= to ? {value: n++, done: false} : {value: undefined, done: true}; }}; }}; return [...range]; }", "[1, 2, 3]"),
            ("{ class Countdown { constructor(n) { this.n = n; } *[Symbol.iterator]() { for (var i = this.n; i > 0; i--) yield i; } } var r = []; for (const x of new Countdown(3)) r.push(x); return r; }", "[3, 2, 1]"),
            ("{ class Pair { constructor(a, b) { this.a = a; this.b = b; } *[Symbol.iterator]() { yield this.a; yield this.b; } } var [x, y] = new Pair(1, 2); return [x, y, Math.max(...new Pair(5, 9))]; }", "[1, 2, 9]"),
            ("{ var it = {[Symbol.iterator]() { return [\"a\", \"b\"][Symbol.iterator](); }}; return [Set(it), new Map([[1, 2]][Symbol.iterator]())]; }", "[Set(2) {\"a\", \"b\"}, Map(1) {1 => 2}]"),
            ("{ var it = {*[Symbol.iterator]() { yield 1; yield 2; }}; function* g() { yield* it; } return [...g()]; }", "[1, 2]"),
            ("{ var it = {*[Symbol.iterator]() { yield 1; }}; return await Promise.all(it); }", "[1]"),

            // Stopping early calls the iterator's return(), but running out or next() throwing doesn't.
            ("{ var log = []; var it = {[Symbol.iterator]() { var n = 0; return {next() { return {value: n++, done: false}; }, return() { log.push(\"closed\"); return {value: undefined, done: true}; }}; }}; for (var x of it) { if (x == 2) break; } var [a] = it; return log; }", "[\"closed\", \"closed\"]"),
            ("{ var log = []; var it = {[Symbol.iterator]() { var n = 0; return {next() { return {value: n, done: n++ == 2}; }, return() { log.push(\"closed\"); return {}; }}; }}; return [[...it], log]; }", "[[0, 1], []]"),
            ("{ var it = {[Symbol.iterator]() { return {next() { throw Error(\"next failed\"); }, return() { throw Error(\"should not close\"); }}; }}; for (var x of it) {} }", "ERROR next failed"),

            // Misbehaving iterables
            ("{ [...{[Symbol.iterator]() { return 1; }}]; }", "ERROR Result of the Symbol.iterator method is not an object: 1"),
            ("{ [...{[Symbol.iterator]() { return {}; }}]; }", "ERROR The iterator has no next method"),
            ("{ [...{[Symbol.iterator]() { return {next() { return 5; }}; }}]; }", "ERROR Iterator result 5 is not an object"),
            ("{ [...{}]; }", "ERROR {} is not iterable, so it can't be spread"),

            // Built-in iterables have iterators too
            ("{ var it = [10, 20][Symbol.iterator](); return [it.next(), it.next(), it.next()]; }", "[{value: 10, done: false}, {value: 20, done: false}, {value: undefined, done: true}]"),
            ("{ var it = \"hi\"[Symbol.iterator](); it.next(); return [...it]; }", "[\"i\"]"),
            ("{ var it = Map([[1, \"a\"]])[Symbol.iterator](); return it.next().value; }", "[1, \"a\"]"),
            ("{ var it = Set([1])[Symbol.iterator](); return it[Symbol.iterator]() === it; }", "true"),
            ("{ function* g() { yield 1; } var gen = g(); return gen[Symbol.iterator]() === gen; }", "true"),
            ("{ return typeof [][Symbol.iterator]; }", "function"),
            ("{ return Symbol.iterator.toString(); }", "Symbol(Symbol.iterator)"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

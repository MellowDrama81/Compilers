using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// <c>Proxy</c> (each trap, function proxies, revoking) and <c>Reflect</c>; BigInt; WeakMap and WeakSet.
    /// Expected values were checked against Node.
    /// </summary>
    public class ReflectionTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // The README's examples
            ("{ const logged = []; const watched = new Proxy({}, { set(target, key, value) { logged.push(key); target[key] = value; return true; }, }); watched.x = 1; " +
             "return [logged, Reflect.ownKeys({a: 1, [Symbol(\"s\")]: 2})]; }", "[[\"x\"], [\"a\", Symbol(s)]]"),
            ("{ return [2n ** 64n, 7n / 2n, BigInt(\"0xff\") + 1n]; }", "[18446744073709551616n, 3n, 256n]"),
            ("{ const id = Symbol(\"id\"); const user = {name: \"Ann\", [id]: 7}; class Countdown { constructor(from) { this.from = from; } *[Symbol.iterator]() { for (let i = this.from; i > 0; i--) yield i; } } " +
             "return [user[id], Object.keys(user), [...new Countdown(3)]]; }", "[7, [\"name\"], [3, 2, 1]]"),

            // Proxy traps
            ("{ var p = new Proxy({a: 1}, {get(target, key) { return key in target ? target[key] : \"default\"; }}); return [p.a, p.b]; }", "[1, \"default\"]"),
            ("{ var log = []; var p = new Proxy({}, {set(target, key, value) { log.push(key); target[key] = value * 2; return true; }}); p.x = 5; return [p.x, log]; }", "[10, [\"x\"]]"),
            ("{ var p = new Proxy({}, {set() { return false; }}); p.x = 1; }", "ERROR 'set' on proxy: trap returned falsish for property 'x'"),
            ("{ var p = new Proxy({}, {has(target, key) { return key.startsWith(\"a\"); }}); return [\"apple\" in p, \"pear\" in p]; }", "[true, false]"),
            ("{ var log = []; var p = new Proxy({a: 1}, {deleteProperty(target, key) { log.push(key); delete target[key]; return true; }}); delete p.a; return [log, p.a]; }", "[[\"a\"], undefined]"),
            ("{ var p = new Proxy({a: 1, b: 2, c: 3}, {ownKeys(target) { return [\"a\", \"c\"]; }}); var r = []; for (var k in p) r.push(k); return [Object.keys(p), r, {...p}]; }", "[[\"a\", \"c\"], [\"a\", \"c\"], {a: 1, c: 3}]"),
            ("{ class A {} var p = new Proxy({}, {getPrototypeOf() { return A.prototype; }}); return [p instanceof A, Object.getPrototypeOf(p) === A.prototype]; }", "[true, true]"),
            ("{ var p = new Proxy({x: 1}, {}); p.y = 2; return [p.x, p.y, \"y\" in p, Object.keys(p)]; }", "[1, 2, true, [\"x\", \"y\"]]"),
            ("{ var target = {}; var p = new Proxy(target, {}); p.z = 3; return target.z; }", "3"),
            ("{ return [typeof new Proxy({}, {}), typeof new Proxy(function() {}, {})]; }", "[\"object\", \"function\"]"),
            ("{ var p = new Proxy([1, 2], {}); return [...p]; }", "[1, 2]"),
            ("{ return new Proxy({a: 1}, {}); }", "{a: 1}"),

            // Function proxies
            ("{ var p = new Proxy((a, b) => a + b, {apply(target, thisArg, args) { return target(...args) * 10; }}); return p(1, 2); }", "30"),
            ("{ var log = []; var p = new Proxy(function(x) { return x; }, {apply(target, thisArg, args) { log.push(args.length); return target.apply(thisArg, args); }}); return [p(7), log]; }", "[7, [1]]"),
            ("{ class Point { constructor(x) { this.x = x; } } var P = new Proxy(Point, {construct(target, args) { return new target(args[0] * 2); }}); return new P(4); }", "Point {x: 8}"),
            ("{ class Point { constructor(x) { this.x = x; } } var P = new Proxy(Point, {}); var p = new P(1); return [p, p instanceof Point]; }", "[Point {x: 1}, true]"),
            ("{ var P = new Proxy(function() {}, {construct() { return 1; }}); new P(); }", "ERROR The proxy's 'construct' trap must return an object"),

            // Revoking, and misuse
            ("{ var r = Proxy.revocable({a: 1}, {}); var before = r.proxy.a; r.revoke(); try { r.proxy.a; } catch (e) { return [before, e.message]; } }", "[1, \"Cannot perform 'get' on a proxy that has been revoked\"]"),
            ("{ Proxy({}, {}); }", "ERROR Constructor Proxy requires 'new'"),
            ("{ new Proxy(1, {}); }", "ERROR Cannot create proxy with a non-object as target or handler"),
            ("{ new Proxy({}, {get: 5}).x; }", "ERROR The proxy's 'get' trap is not a function"),

            // Reflect
            ("{ var o = {a: 1}; return [Reflect.get(o, \"a\"), Reflect.has(o, \"a\"), Reflect.set(o, \"b\", 2), o]; }", "[1, true, true, {a: 1, b: 2}]"),
            ("{ var o = Object.freeze({a: 1}); return [Reflect.set(o, \"a\", 2), Reflect.deleteProperty(o, \"a\"), Reflect.defineProperty(o, \"b\", {value: 1})]; }", "[false, false, false]"),
            ("{ var s = Symbol(\"s\"); var o = {a: 1, [s]: 2}; Object.defineProperty(o, \"hidden\", {value: 3}); return Reflect.ownKeys(o).length; }", "3"),
            ("{ return Reflect.apply(Math.max, null, [1, 5, 3]); }", "5"),
            ("{ class A { constructor(x) { this.x = x; } } return Reflect.construct(A, [2]); }", "A {x: 2}"),
            ("{ class A {} class B extends A {} var b = Reflect.construct(A, [], B); return [b instanceof B, b instanceof A]; }", "[true, true]"),
            ("{ var proto = {}; var o = {}; return [Reflect.setPrototypeOf(o, proto), Reflect.getPrototypeOf(o) === proto, Reflect.getPrototypeOf({}) === Object.prototype]; }", "[true, true, true]"),
            ("{ var o = {}; Reflect.preventExtensions(o); return [Reflect.isExtensible(o), Reflect.getOwnPropertyDescriptor({a: 1}, \"a\").value]; }", "[false, 1]"),
            ("{ var o = {get double() { return this.n * 2; }, n: 1}; return Reflect.get(o, \"double\", {n: 5}); }", "10"),
            ("{ Reflect.get(1, \"a\"); }", "ERROR Reflect.get called on non-object"),

            // BigInt
            ("{ return [2n ** 64n, 7n / 2n, -7n / 2n, -7n % 3n, 5n - 8n, 6n * 7n]; }", "[18446744073709551616n, 3n, -3n, -1n, -3n, 42n]"),
            ("{ return [typeof 1n, 1n == 1, 1n === 1, 1n == \"1\", 2n > 1, 1n < 1.5, 0n == false, 10n > 9n]; }", "[\"bigint\", true, false, true, true, true, true, true]"),
            ("{ return [String(10n), \"\" + 10n, `${10n}`, 255n.toString(16), (-255n).toString(2), 10n.toString()]; }", "[\"10\", \"10\", \"10\", \"ff\", \"-11111111\", \"10\"]"),
            ("{ return [BigInt(42), BigInt(\"0xff\"), BigInt(\" 12 \"), BigInt(true), BigInt(\"-5\")]; }", "[42n, 255n, 12n, 1n, -5n]"),
            ("{ return [5n & 3n, 5n | 3n, 5n ^ 3n, ~5n, 1n << 70n, -16n >> 2n]; }", "[1n, 7n, 6n, -6n, 1180591620717411303424n, -4n]"),
            ("{ var x = 5n; x++; ++x; x--; x += 10n; return [x, -x, 0n ? \"yes\" : \"no\", !1n]; }", "[16n, -16n, \"no\", false]"),
            ("{ return [BigInt.asIntN(8, 255n), BigInt.asUintN(8, -1n), 1_000_000n]; }", "[-1n, 255n, 1000000n]"),
            ("{ return Map([[1n, \"big\"], [1, \"small\"]]).get(1n); }", "big"),
            ("{ return [1n, 3n, 2n].sort(); }", "[1n, 2n, 3n]"),
            ("{ return 1n + 1; }", "ERROR Cannot mix BigInt and other types, use explicit conversions"),
            ("{ return +1n; }", "ERROR Cannot convert a BigInt value to a number"),
            ("{ return Math.abs(-1n); }", "ERROR Cannot convert a BigInt value to a number"),
            ("{ return 1n / 0n; }", "ERROR Division by zero"),
            ("{ return 2n ** -1n; }", "ERROR Exponent must be non-negative"),
            ("{ return 1n >>> 1n; }", "ERROR BigInts have no unsigned right shift, use >> instead"),
            ("{ return BigInt(1.5); }", "ERROR The number 1.5 cannot be converted to a BigInt because it is not an integer"),
            ("{ return BigInt(\"1.5\"); }", "ERROR Cannot convert 1.5 to a BigInt"),
            ("{ new BigInt(1); }", "ERROR BigInt is not a constructor"),
            ("{ return JSON.stringify({a: 1n}); }", "ERROR Do not know how to serialize a BigInt"),

            // WeakMap and WeakSet
            ("{ var w = new WeakMap(); var k = {}; w.set(k, \"v\").set([], 1); return [w.get(k), w.has(k), w.has({}), w.delete(k), w.has(k), w]; }", "[\"v\", true, false, true, false, WeakMap {<items unknown>}]"),
            ("{ var a = {}, b = {}; var w = new WeakMap([[a, 1], [b, 2]]); return [w.get(a), w.get(b), w.size, typeof w.keys]; }", "[1, 2, undefined, \"undefined\"]"),
            ("{ var s = new WeakSet(); var o = {}; s.add(o); return [s.has(o), s.has({}), s.delete(o), s.has(o), s instanceof WeakSet]; }", "[true, false, true, false, true]"),
            ("{ var w = new WeakMap(); var sym = Symbol(\"local\"); w.set(sym, 1); return [w.get(sym), w.get(1), w.has(\"a\")]; }", "[1, undefined, false]"),
            ("{ new WeakMap().set(1, 2); }", "ERROR Invalid value used in weak map: 1"),
            ("{ new WeakSet().add(Symbol.for(\"shared\")); }", "ERROR Invalid value used in weak set: Symbol(shared)"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

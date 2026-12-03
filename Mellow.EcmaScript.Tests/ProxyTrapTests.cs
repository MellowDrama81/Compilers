using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// The proxy traps added in Phase 7 (<c>getOwnPropertyDescriptor</c>, <c>defineProperty</c>, <c>setPrototypeOf</c>,
    /// <c>isExtensible</c> and <c>preventExtensions</c>), and freezing and sealing lists.
    /// </summary>
    public class ProxyTrapTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // getOwnPropertyDescriptor
            ("""{ var p = new Proxy({}, { getOwnPropertyDescriptor(t, k) { return { value: k + "!", writable: true, enumerable: true, configurable: true }; } }); return Object.getOwnPropertyDescriptor(p, "x").value; }""", "x!"),
            ("""{ var p = new Proxy({ a: 1 }, {}); return Object.getOwnPropertyDescriptor(p, "a"); }""", "{value: 1, writable: true, enumerable: true, configurable: true}"),
            ("""{ var p = new Proxy({ a: 1 }, { getOwnPropertyDescriptor: () => undefined }); return [Object.getOwnPropertyDescriptor(p, "a"), Reflect.getOwnPropertyDescriptor(p, "a")]; }""", "[undefined, undefined]"),
            ("""{ var p = new Proxy({}, { getOwnPropertyDescriptor: () => 5 }); try { Object.getOwnPropertyDescriptor(p, "a"); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ var p = new Proxy({ a: 1, b: 2 }, { ownKeys: () => ["a"] }); return Object.keys(Object.getOwnPropertyDescriptors(p)); }""", "[\"a\"]"),

            // defineProperty
            ("""{ var log = []; var t = {}; var p = new Proxy(t, { defineProperty(t, k, d) { log.push(k, d.value); return Reflect.defineProperty(t, k, d); } }); Object.defineProperty(p, "x", { value: 1, writable: true }); return [log, t.x]; }""", "[[\"x\", 1], 1]"),
            ("""{ var p = new Proxy({}, { defineProperty: () => false }); try { Object.defineProperty(p, "x", { value: 1 }); } catch (e) { return [e.name, Reflect.defineProperty(p, "x", { value: 1 })]; } }""", "[\"TypeError\", false]"),
            ("""{ var t = {}; var p = new Proxy(t, {}); Object.defineProperty(p, "x", { value: 2, enumerable: true }); return [t.x, Object.keys(t)]; }""", "[2, [\"x\"]]"),
            ("""{ var t = {}; var p = new Proxy(t, {}); Object.defineProperties(p, { a: { value: 1 }, b: { value: 2 } }); return [t.a, t.b]; }""", "[1, 2]"),

            // setPrototypeOf
            ("""{ var proto = { hi: () => "hi" }; var t = {}; var p = new Proxy(t, {}); Object.setPrototypeOf(p, proto); return t.hi(); }""", "hi"),
            ("""{ var p = new Proxy({}, { setPrototypeOf: () => false }); try { Object.setPrototypeOf(p, {}); } catch (e) { return [e.name, Reflect.setPrototypeOf(p, {})]; } }""", "[\"TypeError\", false]"),
            ("""{ var seen; var p = new Proxy({}, { setPrototypeOf(t, proto) { seen = proto; return true; } }); var proto = {}; Reflect.setPrototypeOf(p, proto); return seen === proto; }""", "true"),
            ("""{ var o = Object.preventExtensions({}); return [Reflect.setPrototypeOf(o, {}), Reflect.setPrototypeOf(o, Object.prototype)]; }""", "[false, true]"),
            ("""{ var a = {}; var b = Object.create(a); return Reflect.setPrototypeOf(a, b); }""", "false"),

            // isExtensible and preventExtensions
            ("""{ var t = {}; var p = new Proxy(t, {}); var before = Object.isExtensible(p); Object.preventExtensions(p); return [before, Object.isExtensible(p), Object.isExtensible(t)]; }""", "[true, false, false]"),
            ("""{ var log = []; var p = new Proxy({}, { isExtensible(t) { log.push("asked"); return Reflect.isExtensible(t); } }); return [Object.isExtensible(p), log]; }""", "[true, [\"asked\"]]"),
            ("""{ var p = new Proxy({}, { isExtensible: () => false }); try { Object.isExtensible(p); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ var p = new Proxy({}, { preventExtensions: () => false }); try { Object.preventExtensions(p); } catch (e) { return [e.name, Reflect.preventExtensions(p)]; } }""", "[\"TypeError\", false]"),
            ("""{ var p = new Proxy({}, { preventExtensions: () => true }); try { Object.preventExtensions(p); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ var p = new Proxy({}, { preventExtensions(t) { Object.preventExtensions(t); return true; } }); return Reflect.preventExtensions(p) && !Object.isExtensible(p); }""", "true"),
            ("""{ var p = Proxy.revocable({}, {}); p.revoke(); try { Object.isExtensible(p.proxy); } catch (e) { return e.name; } }""", "TypeError"),

            // Freezing lists
            ("""{ var a = Object.freeze([1, 2]); try { a[0] = 9; } catch (e) { return [e.name, a]; } }""", "[\"TypeError\", [1, 2]]"),
            ("""{ var a = Object.freeze([1, 2]); var errors = []; for (var f of [() => a.push(3), () => a.pop(), () => a.sort(), () => a.reverse(), () => a.fill(0), () => a.splice(0, 1), () => { a.length = 0; }, () => { delete a[0]; }]) { try { f(); errors.push("ok"); } catch (e) { errors.push(e.name); } } return [errors, a]; }""",
                "[[\"TypeError\", \"TypeError\", \"TypeError\", \"TypeError\", \"TypeError\", \"TypeError\", \"TypeError\", \"TypeError\"], [1, 2]]"),
            ("""{ var a = Object.freeze([3, 1, 2]); return [a.toSorted(), a.map(x => x * 2), a.slice(1), a.concat([4]), a]; }""", "[[1, 2, 3], [6, 2, 4], [1, 2], [3, 1, 2, 4], [3, 1, 2]]"),
            ("""{ var a = Object.seal([1, 2]); a[0] = 5; var errors = []; for (var f of [() => a.push(3), () => a.pop(), () => a.shift(), () => { a.length = 1; }]) { try { f(); errors.push("ok"); } catch (e) { errors.push(e.name); } } a.sort((x, y) => y - x); return [errors, a]; }""",
                "[[\"TypeError\", \"TypeError\", \"TypeError\", \"TypeError\"], [5, 2]]"),
            ("""{ var a = Object.preventExtensions([1, 2, 3]); var r = a.pop(); a[0] = 9; try { a.push(4); } catch (e) { return [r, a, e.name, e.message]; } }""", "[3, [9, 2], \"TypeError\", \"Cannot add property 2, object is not extensible\"]"),
            ("""{ var a = [1]; return [Object.isFrozen(a), Object.isSealed(a), Object.isExtensible(a), Object.isFrozen(Object.freeze(a)), Object.isSealed(a), Object.isExtensible(a)]; }""", "[false, false, true, true, true, false]"),
            ("""{ var a = Object.seal([1]); return [Object.isFrozen(a), Object.isSealed(a), Object.isFrozen(Object.freeze(a))]; }""", "[false, true, true]"),
            ("""{ var a = Object.freeze([1]); return [Object.getOwnPropertyDescriptor(a, 0), Object.getOwnPropertyDescriptor(a, "length"), Object.getOwnPropertyDescriptor([1], "1")]; }""",
                "[{value: 1, writable: false, enumerable: true, configurable: false}, {value: 1, writable: false, enumerable: false, configurable: false}, undefined]"),
            ("""{ var a = Object.freeze([[1]]); a[0].push(2); return a; }""", "[[1, 2]]"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

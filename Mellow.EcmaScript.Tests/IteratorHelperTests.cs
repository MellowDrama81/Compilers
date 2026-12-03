using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>The iterator helpers, the <c>Iterator</c> global, <c>Promise.withResolvers</c> and <c>Array.fromAsync</c>.</summary>
    public class IteratorHelperTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Lazy helpers
            ("""{ return [1, 2, 3].values().map(x => x * 2).filter(x => x > 2).toArray(); }""", "[4, 6]"),
            ("""{ function* g() { let i = 0; while (true) yield i++; } return g().drop(2).take(3).toArray(); }""", "[2, 3, 4]"),
            ("""{ return [[1, 2], [3]].values().flatMap(x => x).toArray(); }""", "[1, 2, 3]"),
            ("""{ return [1, 2, 3].values().map((x, i) => x + ":" + i).toArray(); }""", """["1:0", "2:1", "3:2"]"""),
            ("""{ var log = []; var it = [1, 2, 3].values().map(x => { log.push(x); return x; }); log.push("made"); it.next(); return log; }""", """["made", 1]"""),
            ("""{ function* g() { try { yield 1; yield 2; } finally { log.push("closed"); } } var log = []; g().take(1).toArray(); return log; }""", """["closed"]"""),
            ("""{ try { [1].values().take(-1); } catch (e) { return e.name; } }""", "RangeError"),
            ("""{ try { [1].values().map(5); } catch (e) { return e.name; } }""", "TypeError"),

            // Eager helpers
            ("""{ return [1, 2, 3].values().reduce((a, b) => a + b); }""", "6"),
            ("""{ return [1, 2, 3].values().reduce((a, b) => a + b, 10); }""", "16"),
            ("""{ try { [].values().reduce((a, b) => a + b); } catch (e) { return e.name; } }""", "TypeError"),
            ("""{ var out = []; [5, 6].values().forEach((x, i) => out.push([x, i])); return out; }""", "[[5, 0], [6, 1]]"),
            ("""{ return [[1, 2, 3].values().some(x => x > 2), [1, 2, 3].values().every(x => x > 2), [1, 2, 3].values().find(x => x > 1)]; }""", "[true, false, 2]"),

            // On every built-in iterator
            ("""{ function* g() { yield 1; yield 2; } return g().map(x => x * 10).toArray(); }""", "[10, 20]"),
            ("""{ return [new Set([1, 2]).values().map(x => x + 1).toArray(), "ab"[Symbol.iterator]().toArray(), new Map([[1, 2]]).entries().toArray()]; }""", "[[2, 3], [\"a\", \"b\"], [[1, 2]]]"),
            ("""{ return [...new Map([["a", 1]]).keys()]; }""", "[\"a\"]"),
            ("""{ return Object.prototype.toString.call([].values()); }""", "[object Iterator]"),

            // Iterator
            ("""{ return Iterator.from({ i: 0, next() { return { done: this.i > 2, value: this.i++ }; } }).map(x => x * 2).toArray(); }""", "[0, 2, 4]"),
            ("""{ return Iterator.from([1, 2]).toArray(); }""", "[1, 2]"),
            ("""{ function* g() {} return [[].values() instanceof Iterator, g() instanceof Iterator, [] instanceof Iterator]; }""", "[true, true, false]"),

            // Promise.withResolvers
            ("""{ const { promise, resolve } = Promise.withResolvers(); Promise.resolve().then(() => resolve(5)); return await promise; }""", "5"),
            ("""{ const { promise, reject } = Promise.withResolvers(); reject("no"); try { await promise; } catch (e) { return e; } }""", "no"),

            // Array.fromAsync
            ("""{ async function* g() { yield 1; yield 2; } return await Array.fromAsync(g()); }""", "[1, 2]"),
            ("""{ return await Array.fromAsync([Promise.resolve(1), 2], x => x * 10); }""", "[10, 20]"),
            ("""{ return await Array.fromAsync({ length: 2, 0: "a", 1: Promise.resolve("b") }); }""", "[\"a\", \"b\"]"),
            ("""{ return Array.fromAsync([]) instanceof Promise; }""", "true"),
            ("""{ async function* g() { throw Error("bad"); } try { await Array.fromAsync(g()); } catch (e) { return e.message; } }""", "bad"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

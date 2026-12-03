using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Map and Set: their methods, insertion order, key equality, constructors and printing.</summary>
    public class CollectionTests
    {
        private static readonly (string Source, string Expected)[] programs =
        {
            // Map
            ("{ var m = Map(); m.set(\"a\", 1).set(\"b\", 2); return [m.get(\"a\"), m.get(\"z\"), m.size, m.has(\"b\"), m.has(\"z\")]; }", "[1, undefined, 2, true, false]"),
            ("{ var m = Map(); m.set(\"a\", 1); m.set(2, [3]); return m; }", "Map(2) {\"a\" => 1, 2 => [3]}"),
            ("{ return Map(); }", "Map(0) {}"),
            ("{ var m = Map([[\"b\", 1], [\"a\", 2]]); m.set(\"b\", 3); return [[...m.keys()], [...m.values()]]; }", "[[\"b\", \"a\"], [3, 2]]"),
            ("{ var m = Map([[\"a\", 1]]); return [m.delete(\"a\"), m.delete(\"a\"), m.size]; }", "[true, false, 0]"),
            ("{ var m = Map([[\"a\", 1], [\"b\", 2]]); m.clear(); return [m.size, m.get(\"a\")]; }", "[0, undefined]"),
            ("{ var m = Map(); m.set(1, \"int\"); return [m.get(1.0), m.get(\"1\"), m.has(NaN)]; }", "[\"int\", undefined, false]"),
            ("{ var m = Map(); m.set(NaN, \"nan\"); return m.get(0 / 0); }", "nan"),
            ("{ var m = Map(); m.set(0, \"zero\"); return m.get(0 * -1.0); }", "zero"),
            ("{ var m = Map(); m.set(\"a\", 1); return m.get(\"abc\"[0]); }", "1"),
            ("{ var k = {}; var m = Map(); m.set(k, 1); return [m.get(k), m.get({})]; }", "[1, undefined]"),
            ("{ var m = Map([[\"a\", 1], [\"b\", 2]]); var out = []; m.forEach(function(v, k, map) { out.push(k + \"=\" + v + (map === m)); }); return [[...m.entries()], out]; }", "[[[\"a\", 1], [\"b\", 2]], [\"a=1true\", \"b=2true\"]]"),
            ("{ var a = Map([[\"x\", 1]]); var b = Map(a); b.set(\"y\", 2); return [a.size, b.size]; }", "[1, 2]"),
            ("{ return Map({a: 1, b: 2}).get(\"b\"); }", "2"),
            ("{ return [Object.fromEntries(Map([[\"a\", 1]])), Object.keys(Map([[\"a\", 1]]))]; }", "[{a: 1}, []]"),
            ("{ var m = Map(); m.set(\"self\", m); return m; }", "Map(1) {\"self\" => Map {...}}"),
            ("{ return [Map() == Map(), Map() ? \"truthy\" : \"falsy\", Map().missing]; }", "[false, \"truthy\", undefined]"),
            ("{ return Map(5); }", "ERROR Map expects a list of [key, value] pairs, not 5"),
            ("{ return Map([1]); }", "ERROR Map expects a list of [key, value] pairs"),
            ("{ var m = Map(); m.size = 3; }", "ERROR Use map.set(key, value) to add entries to a Map"),
            ("{ var g = Map().get; g(1); }", "ERROR get called on something that isn't a Map"),
            // Set
            ("{ var s = Set([1, 2, 2, 3, 1]); return [s.size, s.has(2), s.has(4), [...s.values()]]; }", "[3, true, false, [1, 2, 3]]"),
            ("{ var s = Set(); s.add(1).add(1.0).add(\"1\"); return s; }", "Set(2) {1, \"1\"}"),
            ("{ return [Set([NaN, 0 / 0]).size, Set([0, 0 * -1.0]).size]; }", "[1, 1]"),
            ("{ var s = Set([1, 2]); return [s.delete(1), s.delete(1), [...s.values()]]; }", "[true, false, [2]]"),
            ("{ var s = Set([1, 2]); s.clear(); return s.size; }", "0"),
            ("{ return Set(\"hello\"); }", "Set(4) {\"h\", \"e\", \"l\", \"o\"}"),
            ("{ return [[...Set(Map([[\"a\", 1]])).values()], [...Set(Set([1])).values()]]; }", "[[[\"a\", 1]], [1]]"),
            ("{ return [[...Set([1]).entries()], [...Set([1]).keys()]]; }", "[[[1, 1]], [1]]"),
            ("{ var out = []; Set([\"a\"]).forEach(function(v, k, set) { out.push(v === k, set.size); }); return out; }", "[true, 1]"),
            ("{ return [...Set([3, 1, 3, 2]).values()]; }", "[3, 1, 2]"),
            ("{ var o = {}; return [Set([{}, {}]).size, Set([o, o]).size]; }", "[2, 1]"),
            ("{ var s = Set(); s.add(s); return s; }", "Set(1) {Set {...}}"),
            ("{ return Set(5); }", "ERROR Set expects a list, not 5"),
            ("{ var s = Set(); s.size = 1; }", "ERROR Use set.add(value) to add values to a Set"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

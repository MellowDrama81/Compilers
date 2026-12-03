using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// The built-ins added in the audit against JavaScript: more list, string and number methods, <c>Array</c>, the rest
    /// of <c>Math</c>, Set algebra, <c>groupBy</c>, and <c>Object</c>'s freezing, property descriptors and prototypes.
    /// Expected values were checked against Node.
    /// </summary>
    public class MoreBuiltinTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            // Lists
            ("[1, 2, 3].at(-1)", "3"), ("[1, 2, 3].at(5)", "undefined"), ("[1, 2, 3].at()", "1"),
            ("[1, [2, [3, [4]]]].flat()", "[1, 2, [3, [4]]]"), ("[1, [2, [3, [4]]]].flat(Infinity)", "[1, 2, 3, 4]"), ("[1, [2]].flat(0)", "[1, [2]]"),
            ("[1, 2].flatMap(x => [x, x * 10])", "[1, 10, 2, 20]"), ("[1, 2].flatMap(x => x)", "[1, 2]"),
            ("[1, 2, 3, 4].findLast(x => x % 2 == 1)", "3"), ("[1, 2, 3, 4].findLastIndex(x => x > 9)", "-1"),
            ("[1, 2, 3, 4].fill(0, 1, 3)", "[1, 0, 0, 4]"), ("[1, 2, 3].fill(9)", "[9, 9, 9]"), ("[1, 2, 3, 4, 5].copyWithin(0, 3)", "[4, 5, 3, 4, 5]"),
            ("[\"a\", \"b\", \"c\"].reduceRight((acc, x) => acc + x)", "cba"), ("[].reduceRight((a, b) => a)", "ERROR reduceRight of an empty list with no initial value"),
            ("[3, 1, 2].toSorted()", "[1, 2, 3]"), ("[1, 2, 3].toReversed()", "[3, 2, 1]"), ("[1, 2, 3, 4].toSpliced(1, 2, \"x\")", "[1, \"x\", 4]"),
            ("[1, 2, 3].with(-1, 9)", "[1, 2, 9]"), ("[1].with(5, 0)", "ERROR Invalid index : 5"),
            ("[...[\"a\", \"b\"].keys()]", "[0, 1]"), ("[...[\"a\", \"b\"].entries()]", "[[0, \"a\"], [1, \"b\"]]"), ("[...[\"a\"].values()]", "[\"a\"]"),
            ("Array.isArray([]) && !Array.isArray({length: 0})", "true"), ("Array.of(7, 8)", "[7, 8]"), ("Array(3)", "[undefined, undefined, undefined]"),
            ("new Array(1, 2)", "[1, 2]"), ("Array(-1)", "ERROR Invalid array length"), ("Array.from(\"ab\")", "[\"a\", \"b\"]"),
            ("Array.from({length: 3}, (x, i) => i * 2)", "[0, 2, 4]"), ("Array.from(Set([1, 1, 2]))", "[1, 2]"), ("[] instanceof Array", "true"),

            // Strings
            ("\"abc\".at(-1)", "c"), ("\"abc\".charCodeAt(1)", "98"), ("\"abc\".charCodeAt(9)", "NaN"), ("\"😀\".codePointAt(0)", "128512"),
            ("\"😀\".charCodeAt(0)", "55357"), ("String.fromCharCode(72, 105)", "Hi"), ("String.fromCodePoint(128512) == \"😀\"", "true"),
            ("String.fromCodePoint(-1)", "ERROR Invalid code point -1"), ("\"e\\u0301\".normalize().length", "1"), ("\"é\".normalize(\"NFD\").length", "2"),
            ("\"a\".localeCompare(\"b\")", "-1"), ("\"b\".localeCompare(\"a\")", "1"), ("\"a\".localeCompare(\"a\")", "0"), ("\"x\".normalize(\"bad\")", "ERROR The normalization form should be one of NFC, NFD, NFKC, NFKD, not bad"),

            // Numbers
            ("(123.456).toPrecision(4)", "123.5"), ("(0.000123).toPrecision(2)", "0.00012"), ("(123456).toPrecision(2)", "1.2e+5"), ("(1e-7).toPrecision(2)", "1.0e-7"),
            ("(5).toPrecision(3)", "5.00"), ("(0).toPrecision(3)", "0.00"), ("(99.99).toPrecision(2)", "1.0e+2"), ("(1.5).toPrecision()", "1.5"),
            ("(123.456).toExponential(2)", "1.23e+2"), ("(0.00015).toExponential(1)", "1.5e-4"), ("(12345).toExponential()", "1.2345e+4"), ("(5).toExponential(0)", "5e+0"),
            ("(1).toPrecision(0)", "ERROR toPrecision() argument must be between 1 and 100"), ("NaN.toPrecision(2)", "NaN"),
            ("Number.isSafeInteger(2 ** 53 - 1)", "true"), ("Number.isSafeInteger(2 ** 53)", "false"), ("Number.MAX_VALUE > 1e308", "true"), ("Number.MIN_VALUE > 0", "true"),

            // Math
            ("Math.log10(1000)", "3"), ("Math.sinh(0)", "0"), ("Math.tanh(Infinity)", "1"), ("Math.clz32(1)", "31"), ("Math.imul(3, 4)", "12"),
            ("Math.imul(0xffffffff, 5)", "-5"), ("Math.fround(5.5)", "5.5"), ("Math.LN2 > 0.69 && Math.SQRT2 > 1.41", "true"),

            // Sets and grouping
            ("Set([1, 2]).union(Set([2, 3]))", "Set(3) {1, 2, 3}"), ("Set([1, 2]).intersection(Set([2, 3]))", "Set(1) {2}"),
            ("Set([1, 2]).difference(Set([2, 3]))", "Set(1) {1}"), ("Set([1, 2]).symmetricDifference(Set([2, 3]))", "Set(2) {1, 3}"),
            ("[Set([1]).isSubsetOf(Set([1, 2])), Set([1, 2]).isSupersetOf(Set([1])), Set([1]).isDisjointFrom(Set([2]))]", "[true, true, true]"),
            ("Set([1]).union([1])", "ERROR union expects a Set, not [1]"),
            ("Object.groupBy([1, 2, 3, 4], x => x % 2 ? \"odd\" : \"even\")", "{odd: [1, 3], even: [2, 4]}"),
            ("Map.groupBy([1, 2, 3], x => x > 1)", "Map(2) {false => [1], true => [2, 3]}"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            // Freezing and sealing
            ("{ var o = Object.freeze({a: 1}); o.a = 2; }", "ERROR Cannot assign to read only property 'a' of object"),
            ("{ var o = Object.freeze({a: 1}); o.b = 2; }", "ERROR Cannot add property b, object is not extensible"),
            ("{ var o = Object.freeze({a: 1}); delete o.a; }", "ERROR Cannot delete property 'a'"),
            ("{ var o = Object.freeze({a: {b: 1}}); o.a.b = 2; return [o, Object.isFrozen(o), Object.isFrozen(o.a)]; }", "[{a: {b: 2}}, true, false]"),
            ("{ var o = Object.seal({a: 1}); o.a = 2; return [o, Object.isSealed(o), Object.isFrozen(o)]; }", "[{a: 2}, true, false]"),
            ("{ var o = Object.seal({a: 1}); o.b = 1; }", "ERROR Cannot add property b, object is not extensible"),
            ("{ var o = Object.preventExtensions({a: 1}); delete o.a; return [o, Object.isExtensible(o)]; }", "[{}, false]"),
            ("{ var log = []; var o = Object.freeze({set x(v) { log.push(v); }}); o.x = 5; return log; }", "[5]"),
            ("{ return [Object.isFrozen(1), Object.isExtensible(1), Object.freeze(5)]; }", "[true, false, 5]"),
            ("{ class P { constructor() { this.x = 1; Object.freeze(this); } } var p = new P(); p.x = 2; }", "ERROR Cannot assign to read only property 'x' of object"),

            // Property descriptors
            ("{ var o = {}; Object.defineProperty(o, \"hidden\", {value: 1}); return [o.hidden, Object.keys(o), JSON.stringify(o)]; }", "[1, [], \"{}\"]"),
            ("{ var o = {}; Object.defineProperty(o, \"x\", {value: 1}); o.x = 2; }", "ERROR Cannot assign to read only property 'x' of object"),
            ("{ var o = {}; Object.defineProperty(o, \"x\", {value: 1, writable: true, enumerable: true}); o.x = 2; return o; }", "{x: 2}"),
            ("{ var o = {}; Object.defineProperty(o, \"x\", {value: 1}); Object.defineProperty(o, \"x\", {value: 2}); }", "ERROR Cannot redefine property: x"),
            ("{ var o = {}; Object.defineProperty(o, \"x\", {value: 1, writable: true}); Object.defineProperty(o, \"x\", {value: 2}); return o.x; }", "2"),
            ("{ var o = {n: 2}; Object.defineProperty(o, \"double\", {get() { return this.n * 2; }, enumerable: true}); return [o.double, o]; }", "[4, {n: 2, double: [Getter]}]"),
            ("{ var o = {}; Object.defineProperty(o, \"x\", {value: 1, get() {}}); }", "ERROR A property descriptor can't have both a value or writable and a get or set"),
            ("{ return Object.getOwnPropertyDescriptor({a: 1}, \"a\"); }", "{value: 1, writable: true, enumerable: true, configurable: true}"),
            ("{ return Object.getOwnPropertyDescriptor(Object.freeze({a: 1}), \"a\"); }", "{value: 1, writable: false, enumerable: true, configurable: false}"),
            ("{ var d = Object.getOwnPropertyDescriptor({get a() { return 1; }}, \"a\"); return [typeof d.get, d.set, d.enumerable]; }", "[\"function\", undefined, true]"),
            ("{ return Object.getOwnPropertyDescriptor({}, \"a\"); }", "undefined"),
            ("{ var o = Object.defineProperties({}, {a: {value: 1, enumerable: true}, b: {value: 2}}); return [o, o.b]; }", "[{a: 1}, 2]"),
            ("{ class A { m() {} } return [Object.getOwnPropertyNames(A.prototype), Object.keys(A.prototype)]; }", "[[\"constructor\", \"m\"], []]"),
            ("{ return Object.getOwnPropertyNames([7]); }", "[\"0\", \"length\"]"),
            ("{ return Object.getOwnPropertyDescriptors({a: 1}).a.writable; }", "true"),

            // Object.is and prototypes
            ("{ return [Object.is(NaN, NaN), Object.is(0, -0.0), Object.is(1, 1.0), Object.is(\"a\", \"a\"), Object.is({}, {})]; }", "[true, false, true, true, false]"),
            ("{ var proto = {hi() { return \"hi\"; }}; var o = Object.setPrototypeOf({}, proto); return [o.hi(), Object.getPrototypeOf(o) === proto]; }", "[\"hi\", true]"),
            ("{ var a = {}; var b = Object.create(a); Object.setPrototypeOf(a, b); }", "ERROR Cyclic __proto__ value"),
            ("{ var o = Object.setPrototypeOf({a: 1}, null); return Object.getPrototypeOf(o); }", "null"),
            ("{ Object.setPrototypeOf({}, 5); }", "ERROR Object prototype may only be an Object or null: 5"),

            // A method sees its object's members as names, but not a list's or string's built-in methods.
            ("{ var keys = [\"mine\"]; JSON.parse(\"[1]\", function(k, v) { return keys; }); return keys; }", "[\"mine\"]"),
            ("{ var at = 5; return [1, 2].map(function() { return at; }); }", "[5, 5]"),
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);
        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// <c>**</c>, <c>&gt;&gt;&gt;</c>, <c>++</c> and <c>--</c>, <c>typeof</c>, <c>void</c>, <c>delete</c>, <c>in</c> and the comma
    /// operator, and keywords as property names.
    /// </summary>
    public class OperatorTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            // ** is right-associative and binds tighter than * and unary minus's operand can't be its left side.
            ("2 ** 10", "1024"), ("2 ** 3 ** 2", "512"), ("(2 ** 3) ** 2", "64"), ("2 * 3 ** 2", "18"), ("2 ** -1", "0.5"),
            ("(-2) ** 2", "4"), ("-(2 ** 2)", "-4"), ("-2 ** 2", "ERROR Not complete"), ("2 ** 0.5", "1.4142135623730951"),
            ("\"3\" ** 2", "9"), ("2 ** 64", "18446744073709552000"), ("Math.pow(2, 10)", "1024"),
            // >>> works on 32 bits, so its result is never negative.
            ("-1 >>> 0", "4294967295"), ("16 >>> 2", "4"), ("-16 >>> 28", "15"), ("1 >>> 33", "0"), ("4294967296 >>> 0", "0"),
            ("8 >> 1 >>> 1", "2"),
            // typeof
            ("typeof 1", "number"), ("typeof 1.5", "number"), ("typeof \"a\"", "string"), ("typeof 'a'", "string"),
            ("typeof true", "boolean"), ("typeof undefined", "undefined"), ("typeof null", "object"), ("typeof []", "object"),
            ("typeof {}", "object"), ("typeof function() {}", "function"), ("typeof Math.max", "function"), ("typeof Math", "object"),
            ("typeof Map()", "object"), ("typeof missing", "undefined"), ("typeof typeof 1", "string"), ("typeof 1 + 2", "number2"),
            // void
            ("void 0", "undefined"), ("void \"x\"", "undefined"),
            // in
            ("\"a\" in {a: 1}", "true"), ("\"b\" in {a: 1}", "false"), ("0 in [5]", "true"), ("1 in [5]", "false"),
            ("\"0\" in [5]", "true"), ("\"length\" in []", "true"), ("\"push\" in []", "true"), ("-1 in [5]", "false"),
            ("\"a\" in {a: 1} == true", "true"), ("1 + 1 in [0, 0, 0]", "true"),
            ("\"a\" in 5", "ERROR Cannot use 'in' operator to search for 'a' in 5"),
            ("\"a\" in null", "ERROR Cannot use 'in' operator to search for 'a' in null"),
            // The comma operator gives its right operand; elsewhere commas still separate.
            ("1, 2", "2"), ("[1, 2].length", "2"), ("[(1, 2)]", "[2]"), ("[1, 2, 3][0, 2]", "3"),
            // Keywords can be property names, as in JavaScript.
            ("{default: 1}.default", "1"), ("{in: 2, typeof: 3}.typeof", "3"), ("{if: 1}.if", "1"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            // **=
            ("{ var x = 3; x **= 2; return x; }", "9"),
            ("{ var x = 2; return [++x ** 2, x++ ** 2, x]; }", "[9, 9, 4]"),
            ("{ var x = -1; x >>>= 28; return x; }", "15"),
            // ++ and --: prefix gives the new value, postfix the old one.
            ("{ var i = 1; var a = i++; return [a, i]; }", "[1, 2]"),
            ("{ var i = 1; var a = ++i; return [a, i]; }", "[2, 2]"),
            ("{ var i = 1; var a = i--; var b = --i; return [a, b, i]; }", "[1, -1, -1]"),
            ("{ var o = {n: 1}; o.n++; ++o.n; return o.n; }", "3"),
            ("{ var l = [5]; l[0]++; --l[0]; l[0]--; return l; }", "[4]"),
            ("{ var x = 5; return x++ + ++x; }", "12"),
            ("{ var x = 1; return [-x++, x]; }", "[-1, 2]"),
            ("{ var x = 1; return [!x--, x]; }", "[false, 0]"),
            ("{ var x = 1; var y = x++ * 2; return [x, y]; }", "[2, 2]"),
            // The target is converted to a number; the postfix forms give the old value as a number.
            ("{ var s = \"5\"; var old = s++; return [old, s]; }", "[5, 6]"),
            ("{ var x; x++; return x; }", "NaN"),
            ("{ var x = null; x++; return x; }", "1"),
            ("{ var x = 1.5; x++; return x; }", "2.5"),
            // The target's object and key are evaluated once, for ++ and for compound assignment.
            ("{ var i = 0; var l = [10, 20]; l[i++]++; return [i, l]; }", "[1, [11, 20]]"),
            ("{ var i = 0; var l = [1, 2]; l[i++] += 10; return [i, l]; }", "[1, [11, 2]]"),
            ("{ var n = 0; var o = {x: 1}; var f = function() { n += 1; return o; }; f().x++; f().x += 1; return [n, o.x]; }", "[2, 3]"),
            ("{ var n = 0; var o = {}; var f = function() { n += 1; return o; }; f().x ??= 1; f().x ||= 2; f().x &&= 3; return [n, o.x]; }", "[3, 3]"),
            // The longest operator wins, as in JavaScript: a+++b is a++ + b.
            ("{ var a = 1; var b = 2; var c = a+++b; return [a, b, c]; }", "[2, 2, 3]"),
            ("{ var a = 5; var b = 2; var c = a---b; return [a, c]; }", "[4, 3]"),
            ("{ var a = 1; var b = 2; return a + ++b; }", "4"),
            ("{ var a = 1; return [a - -a, - -a, a+ +a]; }", "[2, 1, 2]"),
            ("{ var s = 0; for (var i = 0; i < 4; i++) s += i; return s; }", "6"),
            // void evaluates its operand.
            ("{ var n = 0; var x = void (n = 5); return [x, n]; }", "[undefined, 5]"),
            // delete
            ("{ var o = {a: 1, b: 2}; var r = delete o.a; return [r, o]; }", "[true, {b: 2}]"),
            ("{ var o = {a: 1}; delete o[\"a\"]; return o; }", "{}"),
            ("{ var o = {a: 1}; return [delete o.missing, o]; }", "[true, {a: 1}]"),
            ("{ var o = {a: 1}; delete (o.a); return o; }", "{}"),
            ("{ var l = [1, 2, 3]; var r = delete l[1]; return [r, l, l.length]; }", "[true, [1, undefined, 3], 3]"),
            ("{ var l = [1]; return [delete l.length, l.length]; }", "[false, 1]"),
            ("{ var x = 1; return [delete x, x]; }", "[false, 1]"),
            ("{ return delete 5; }", "true"),
            ("{ var o = null; delete o.a; }", "ERROR Cannot convert null to object"),
            ("{ var o = {a: {b: 1}}; delete o.a.b; return o; }", "{a: {}}"),
            // Through an optional chain: nothing to delete when the chain is skipped.
            ("{ var o = {a: 1}; return [delete o?.a, o]; }", "[true, {}]"),
            ("{ var o = {a: 1}; return [delete o?.[\"a\"], o]; }", "[true, {}]"),
            ("{ var o = null; return delete o?.a; }", "true"),
            ("{ var o = null; return delete o?.a.b; }", "true"),
            ("{ var o = {a: {b: 1}}; delete o?.a.b; return o; }", "{a: {}}"),
            // Keywords as method names.
            ("{ var m = Map(); m.set(\"a\", 1); return [m.delete(\"a\"), m.size]; }", "[true, 0]"),
            // The comma operator
            ("{ var a = 0; var b = (a = 1, a + 1); return [a, b]; }", "[1, 2]"),
            ("{ var a; var b; a = 1, b = 2; return [a, b]; }", "[1, 2]"),
            ("{ var f = function(a, b) { return b; }; return f((1, 2), 3); }", "3"),
            ("{ var x = 1; return x++, x; }", "2"),
            ("{ var s = 0; for (var i = 0, j = 10; i < j; i++, j--) s++; return s; }", "5"),
            ("{ var n = 0; if (n++, n) return \"yes\"; return \"no\"; }", "yes"),
            ("{ var x = 0; var y = (x++, x++, x); return [x, y]; }", "[2, 2]"),
        };

        private static readonly string[] invalid =
        {
            "++1;",
            "var x = 1; x++++;",
            "var x = 1; ++x++;",
            "var a = 1; var b = 1; a--b;",
            "var typeof = 1;",
            "var in = 1;",
            "var delete = 1;",
            "var void = 1;",
            "-2 ** 2;",
            "typeof 2 ** 2;",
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
        public void DoesNotParse(string source) => Assert.Equal("ERROR Not complete", Run("{ " + source + " }"));
    }
}

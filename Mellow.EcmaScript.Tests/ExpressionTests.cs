using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Expressions: operators and precedence, numbers (division, overflow, conversion, formatting), equality, and compound and logical assignment.</summary>
    public class ExpressionTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            ("1 + 2 * 3","7"), ("(1 + 2) * 3","9"), ("10 - 4 - 3","3"), ("1 + 2 + 3 + 4","10"), ("1 + 2 - 3","0"), ("2 * 3 % 4","2"),
            ("-3 + 1","-2"), ("- -3","3"), ("-(1 + 2)","-3"), ("!true","false"), ("!!1","true"), ("~0","-1"), ("+5","5"),
            ("true && false","false"), ("true || false","true"), ("false || false || true","true"), ("1 < 2 && 2 < 3","true"),
            ("true || false && false","true"), ("true ? 1 : 2","1"), ("false ? 1 : true ? 2 : 3","2"), ("1 < 2 ? \"y\" : \"n\"","y"),
            ("1 ^ 2 ^ 3","0"), ("1 | 2 | 4","7"), ("7 & 3 & 1","1"), ("1 | 6 & 3","3"), ("1 ^ 3 & 2","3"),
            ("1 == 1.0","true"), ("1 != 2","true"), ("1 == 2 == false","true"), ("2 >= 3","false"), ("3 > 2","true"), ("2 <= 2","true"), ("\"a\" < \"b\"","true"),
            ("1 + 2 << 1","6"), ("1 << 2 + 1","8"), ("16 >> 2","4"), ("1 << 2 < 5","true"),
            ("7 % 3","1"), ("1 + 1.5","2.5"), ("\"abc\".length","3"), ("\"abc\"[1]", "b"), ("null","null"), ("undefined","undefined"),
            ("1 / 0", "Infinity"),
            ("-1 / 0", "-Infinity"),
            ("0 / 0", "NaN"),
            ("1.0 / 0", "Infinity"),
            ("5 % 0", "NaN"),
            ("7 / 2", "3.5"),
            ("-7 / 2", "-3.5"),
            ("7.0 / 2", "3.5"),
            ("5.5 % 2", "1.5"),
            ("-7 % 3", "-1"),
            ("-5.5 % 2", "-1.5"),
            ("1 / 0 > Number.MAX_VALUE", "true"),
            ("Infinity", "Infinity"),
            ("-Infinity", "-Infinity"),
            ("NaN", "NaN"),
            ("Infinity == 1 / 0", "true"),
            ("isNaN(NaN)", "true"),
            ("Number.POSITIVE_INFINITY", "Infinity"),
            ("[1 / 0, 0 / 0]", "[Infinity, NaN]"),
            ("\"x\" + 1 / 0", "xInfinity"),
            ("Math.pow(10, 21) * 1.0", "1e+21"),
            ("0.1 + 0.2", "0.30000000000000004"),
            ("1.0 / 3", "0.3333333333333333"),
            ("0.0000001 * 1", "1e-7"),
            ("\"\" + 2.5", "2.5"),
            ("(1 / 0).toString()", "Infinity"),
            ("\"5\" - 1", "4"),
            ("\"5\" * \"2\"", "10"),
            ("\"2.5\" * 2", "5"),
            ("\" 12 \" / 4", "3"),
            ("\"\" - 1", "-1"),
            ("\"0x1F\" - 0", "31"),
            ("\"a\" - 1", "NaN"),
            ("-\"3\"", "-3"),
            ("+\"3\"", "3"),
            ("+\"x\"", "NaN"),
            ("+true", "1"),
            ("true + true", "2"),
            ("null * 5", "0"),
            ("undefined + 1", "NaN"),
            ("undefined * 2", "NaN"),
            ("\"6\" & 3", "2"),
            ("1.5 & 1", "1"),
            ("7.9 | 0", "7"),
            ("~\"5\"", "-6"),
            ("\"8\" >> 1", "4"),
            ("NaN | 0", "0"),
            ("\"5\" + 1", "51"),
            ("\"x\" + [1, 2]", "x1,2"),
            ("{a: 1} + \"\"", "[object Object]"),
            ("6 / 2", "3"),
            ("Number.isInteger(6 / 2)", "true"),
            ("Number.isInteger(7 / 2)", "false"),
            ("1 / 3", "0.3333333333333333"),
            ("[10, 20, 30][4 / 2]", "30"),
            ("[10, 20][3 / 2]", "undefined"),
            ("Math.floor(7 / 2)", "3"),
            ("-6 / 3", "-2"),
            // Integers are exactly numbers: beyond 2^53 they round as doubles do.
            ("Number.MAX_SAFE_INTEGER + 1", "9007199254740992"),
            ("Number.MAX_SAFE_INTEGER + 2", "9007199254740992"),
            ("Number.MAX_SAFE_INTEGER + 3", "9007199254740994"),
            ("2 ** 53 + 1 === 2 ** 53", "true"),
            ("9007199254740993", "9007199254740992"),
            ("-Number.MIN_SAFE_INTEGER", "9007199254740991"),
            ("Number.MAX_SAFE_INTEGER * 2", "18014398509481982"),
            ("9223372036854775807", "9223372036854776000"),
            ("9223372036854775807 + 1 > 0", "true"),
            ("Math.abs(-9223372036854775808)", "9223372036854776000"),
            ("99999999999999999999", "100000000000000000000"),
            ("Number.isSafeInteger(2 ** 53)", "false"),
            ("Number.MAX_INTEGER", "undefined"),

            // -0 is a value of its own, as in JavaScript.
            ("-0", "-0"),
            ("0 * -1", "-0"),
            ("-4 % 2", "-0"),
            ("0 / -5", "-0"),
            ("1 / -0", "-Infinity"),
            ("1 / (0 * -1)", "-Infinity"),
            ("-0 === 0", "true"),
            ("Object.is(-0, 0)", "false"),
            ("Object.is(0 * -1, -0)", "true"),
            ("String(-0)", "0"),
            ("`${-0}`", "0"),
            ("JSON.stringify(-0)", "0"),
            ("[-0]", "[-0]"),
            ("-0 + 0", "0"),
            ("Math.round(-0.4)", "-0"),
            ("-(5 - 5)", "-0"),

            // Bitwise operators work on 32-bit integers.
            ("2147483648 | 0", "-2147483648"),
            ("4294967296 | 0", "0"),
            ("4294967297 | 0", "1"),
            ("1 << 31", "-2147483648"),
            ("1 << 32", "1"),
            ("1 << 33", "2"),
            ("-1 >>> 0", "4294967295"),
            ("-1 >>> 28", "15"),
            ("2 ** 32 + 5 >> 0", "5"),
            ("~2147483647", "-2147483648"),
            ("~~3.7", "3"),
            ("~~-3.7", "-3"),
            ("1e21 | 0", "-559939584"),
            ("-1e10 | 0", "-1410065408"),
            ("0xFFFFFFFF & 0xFF", "255"),
            ("0xFFFFFFFF ^ 0", "-1"),
            ("NaN | 0", "0"),
            ("Infinity | 0", "0"),
            ("1 == \"1\"", "true"),
            ("\"1\" == 1", "true"),
            ("0 == \"\"", "true"),
            ("0 == \"0\"", "true"),
            ("\"\" == \"0\"", "false"),
            ("null == undefined", "true"),
            ("undefined == null", "true"),
            ("null == 0", "false"),
            ("undefined == 0", "false"),
            ("null == false", "false"),
            ("true == 1", "true"),
            ("true == \"1\"", "true"),
            ("false == \"0\"", "true"),
            ("false == \"\"", "true"),
            ("2 == true", "false"),
            ("NaN == NaN", "false"),
            ("\"a\" == \"a\"", "true"),
            ("1 == 1.0", "true"),
            ("[1, 2] == \"1,2\"", "true"),
            ("[] == \"\"", "true"),
            ("[0] == false", "true"),
            ("[null] == \"\"", "true"),
            ("{} == \"[object Object]\"", "true"),
            ("Date(0) == Date(0).toString()", "true"),
            ("Error(\"x\") == \"Error: x\"", "true"),
            ("\"abc\"[0] == \"a\"", "true"),
            ("1 != \"1\"", "false"),
            ("null != undefined", "false"),
            ("1 === 1", "true"),
            ("1 === 1.0", "true"),
            ("1 === \"1\"", "false"),
            ("null === undefined", "false"),
            ("NaN === NaN", "false"),
            ("\"a\" === \"a\"", "true"),
            ("\"abc\"[0] === \"a\"", "true"),
            ("true === 1", "false"),
            ("true !== 1", "true"),
            ("1 !== \"1\"", "true"),
            ("1 !== 1", "false"),
            ("[1] === [1]", "false"),
            ("1 + 1 === 2", "true"),
            ("1 === 1 == true", "true"),
            ("[1, \"1\"].indexOf(\"1\")", "1"),
            ("[1, \"1\"].lastIndexOf(1)", "0"),
            ("[NaN].indexOf(NaN)", "-1"),
            ("[NaN].includes(NaN)", "true"),
            ("[\"1\"].includes(1)", "false"),
            // characters compare as one-character strings; objects on either side of ==; joining lists and objects
            ("'a' < 'b'", "true"),
            ("'b' < 'a'", "false"),
            ("'a' < \"b\"", "true"),
            ("\"abc\"[0] < \"abc\"[1]", "true"),
            ("'a' >= \"a\"", "true"),
            ("\"1,2\" == [1, 2]", "true"),
            ("1 == [1]", "true"),
            ("null == {}", "false"),
            ("\"[object Object]\" == {}", "true"),
            ("[1] + 1", "11"),
            ("{a: 1} + 1", "[object Object]1"),
            ("1 + [2]", "12"),
            // && and || return one of their operands, as in JavaScript, not a boolean.
            ("0 || 5", "5"), ("3 || 5", "3"), ("null || \"default\"", "default"), ("\"\" || 0", "0"), ("undefined || null", "null"),
            ("1 && \"yes\"", "yes"), ("0 && \"yes\"", "0"), ("\"\" && 1", ""), ("null && 1", "null"), ("[1] && [2]", "[2]"),
            ("0 || null || \"third\"", "third"), ("1 && 2 && 3", "3"), ("1 && 0 && 3", "0"), ("0 && 1 || 2", "2"), ("NaN || 1", "1"),
            ("(0 || 5) + 1", "6"), ("!(0 || \"\")", "true"), ("[0 || 1, 1 && 0]", "[1, 0]"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = 0; a &&= f(); return [a, calls]; }", "[0, 0]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = 1; a &&= f(); return [a, calls]; }", "[5, 1]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = 1; a ||= f(); return [a, calls]; }", "[1, 0]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = null; a ||= f(); return [a, calls]; }", "[5, 1]"),
            ("{ var o = {}; o.x ||= \"default\"; o.x ||= \"other\"; return o.x; }", "default"),
            ("{ var a = 0; return [a ||= 7, a]; }", "[7, 7]"),
            ("{ var a = \"keep\"; return [a &&= \"\", a]; }", "[\"\", \"\"]"),
            // The right side is evaluated only when needed, and its value is returned as it is.
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; return [0 && f(), 1 || f(), calls]; }", "[0, 1, 0]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; return [1 && f(), 0 || f(), calls]; }", "[5, 5, 2]"),
            ("{ var o = {}; return o === (null || o); }", "true"),
            ("{ var counts = {}; [\"a\", \"b\", \"a\", \"a\"].forEach(function(w) { counts[w] = (counts[w] || 0) + 1; }); return counts; }", "{a: 3, b: 1}"),
            ("{ var greet = function(name) { name = name || \"world\"; return \"hello \" + name; }; return [greet(), greet(\"you\")]; }", "[\"hello world\", \"hello you\"]"),
            ("{ var user = null; return user && user.name; }", "null"),
            ("{ var user = {name: \"Ann\"}; return user && user.name; }", "Ann"),
            ("{ var a = 5; a -= 2; a *= 3; a /= 2; a %= 3; return a; }", "1.5"),
            ("{ var a = 6; a &= 3; a |= 8; a ^= 1; a <<= 2; a >>= 1; return a; }", "22"),
            ("{ var a = 4; a /= 0; return a; }", "Infinity"),
            ("{ var a = [1, 2]; a[0] += 10; a[1] *= 3; return a; }", "[11, 6]"),
            ("{ var s = \"a\"; s += 1; s += true; return s; }", "a1true"),
            ("{ try { return undefined + 1; } catch (e) { return \"threw\"; } }", "NaN"),
            ("{ var Infinity = 5; return Infinity; }", "5"),
            ("{ var a = [1]; return [a === a, a == a, a === [1]]; }", "[true, true, false]"),
            ("{ var a = Number.MAX_SAFE_INTEGER; a += 2; return a; }", "9007199254740992"),
            ("{ var h = 0; for (var c of \"hello\") h = (h * 31 + c.charCodeAt(0)) | 0; return h; }", "99162322"),
            ("{ var h = 0; for (var c of \"hello world, again\") h = (h * 31 + c.charCodeAt(0)) | 0; return h; }", "-538398936"),
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Fact]
        public void ParsesASumAtAnyLevelOfTheGrammar()
        {
            // An expression can be parsed as any precedence level that contains it, here ISum, with whitespace anywhere.
            ISum sum = Parser.Parse<ISum>("  12   +  34 +56+78    + 9 ");
            Assert.Equal(new IntegerValue(189), sum.Resolve(new Context()));
        }

        [Fact]
        public void NumbersFormatTheSameInAnyCulture()
        {
            // German uses a decimal comma; script numbers must still print and join as in JavaScript.
            System.Globalization.CultureInfo original = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.Equal("[2.5, \"x2.5\", \"2.5\", Infinity, -1000000]",
                    Interpreter.Run("{ return [2.5, \"x\" + 2.5, 2.5.toString(), 1 / 0, -1000000]; }").ToString());
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = original;
            }
        }
    }
}

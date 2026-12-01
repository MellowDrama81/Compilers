using Mellow.Compilers;
using Mellow.Script.External;
using Mellow.Script.Values;
using System.Text;

namespace Mellow.Script.Tests
{
    public class ScriptTests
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
            // array and object literals
            ("[1, 2, 3]","[1, 2, 3]"), ("[]","[]"), ("[1, \"a\", 'c', true, null]","[1, \"a\", 'c', true, null]"), ("[1, 2,]","[1, 2]"),
            ("[1, [2, 3]][1][0]","2"), ("[1, 2, 3].length","3"), ("[1 + 1, 2 * 3]","[2, 6]"), ("[,]","ERROR Not complete"),
            ("{a: 1, \"b c\": 2, 3: true}","{a: 1, b c: 2, 3: true}"), ("{}","{}"), ("{a: 1, b: 2,}","{a: 1, b: 2}"),
            ("{a: 1}.a","1"), ("{a: {b: 2}}.a.b","2"), ("{a: [1, {b: \"x\"}]}","{a: [1, {b: \"x\"}]}"), ("{1: \"one\"}[1]","one"),
            ("{if: 1}","ERROR Not complete"), ("{\"if\": 1}","{if: 1}"),
            // number methods, Math, Number, Object and global functions
            ("5.toFixed(2)", "5.00"),
            ("3.14159.toFixed(2)", "3.14"),
            ("(2).toFixed()", "2"),
            ("(-1.5).toFixed(1)", "-1.5"),
            ("1.toFixed(101)", "ERROR toFixed digits must be between 0 and 100"),
            ("255.toString(16)", "ff"),
            ("255.toString(2)", "11111111"),
            ("(-255).toString(16)", "-ff"),
            ("35.toString(36)", "z"),
            ("10.toString()", "10"),
            ("2.5.toString()", "2.5"),
            ("4.0.toString(2)", "100"),
            ("2.5.toString(2)", "ERROR toString with a radix needs a whole number"),
            ("1.toString(1)", "ERROR toString radix must be between 2 and 36"),
            ("5.missing", "undefined"),
            ("Math.PI.toFixed(4)", "3.1416"),
            ("Math.E.toFixed(3)", "2.718"),
            ("Math.abs(-3)", "3"),
            ("Math.abs(-2.5)", "2.5"),
            ("Math.floor(2.7)", "2"),
            ("Math.floor(-2.5)", "-3"),
            ("Math.ceil(2.1)", "3"),
            ("Math.trunc(-2.7)", "-2"),
            ("Math.round(2.5)", "3"),
            ("Math.round(-2.5)", "-2"),
            ("Math.round(2.4)", "2"),
            ("[10, 20, 30][Math.floor(1.9)]", "20"),
            ("Math.sign(-5)", "-1"),
            ("Math.sign(0)", "0"),
            ("Math.sign(2.5)", "1"),
            ("Math.max(1, 5, 3)", "5"),
            ("Math.min(4, 2.5, 3)", "2.5"),
            ("isFinite(Math.max())", "false"),
            ("Math.pow(2, 10)", "1024"),
            ("Math.pow(2, 62)", "4611686018427387904"),
            ("Math.pow(2, 64) > Math.pow(2, 62)", "true"),
            ("Math.pow(2, 0.5).toFixed(3)", "1.414"),
            ("Math.pow(4, -1)", "0.25"),
            ("Math.sqrt(16)", "4"),
            ("Math.cbrt(27)", "3"),
            ("Math.hypot(3, 4)", "5"),
            ("Math.log10(1000)", "3"),
            ("Math.log2(8)", "3"),
            ("Math.cos(0)", "1"),
            ("Math.atan2(0, 1)", "0"),
            ("Math.floor(Math.random() * 10) < 10", "true"),
            ("Math.nothing", "undefined"),
            ("Math", "[Math]"),
            ("Number.isInteger(5)", "true"),
            ("Number.isInteger(5.0)", "true"),
            ("Number.isInteger(5.5)", "false"),
            ("Number.isInteger(\"5\")", "false"),
            ("Number.isNaN(Number.NaN)", "true"),
            ("Number.isNaN(\"x\")", "false"),
            ("isNaN(\"x\")", "true"),
            ("isNaN(\"12\")", "false"),
            ("isFinite(\"12\")", "true"),
            ("isFinite(Number.POSITIVE_INFINITY)", "false"),
            ("Number.isFinite(\"12\")", "false"),
            ("parseInt(\"42px\")", "42"),
            ("parseInt(\"  -17\")", "-17"),
            ("parseInt(\"ff\", 16)", "255"),
            ("parseInt(\"0x1F\")", "31"),
            ("parseInt(\"101\", 2)", "5"),
            ("isNaN(parseInt(\"abc\"))", "true"),
            ("Number.parseInt(\"7\")", "7"),
            ("parseFloat(\"3.5kg\")", "3.5"),
            ("parseFloat(\".5\")", "0.5"),
            ("parseFloat(\"1e3\")", "1000"),
            ("isNaN(parseFloat(\"x\"))", "true"),
            ("Number.MAX_SAFE_INTEGER", "9007199254740991"),
            ("Number.EPSILON > 0 && Number.EPSILON < 0.000001", "true"),
            ("1 + Number.EPSILON > 1", "true"),
            ("Object.keys({a: 1, b: 2})", "[\"a\", \"b\"]"),
            ("Object.values({a: 1, b: 2})", "[1, 2]"),
            ("Object.entries({a: 1, b: 2})", "[[\"a\", 1], [\"b\", 2]]"),
            ("Object.fromEntries([[\"x\", 1], [\"y\", 2]])", "{x: 1, y: 2}"),
            ("Object.keys({1: \"one\"})", "[1]"),
            ("Object.keys({})", "[]"),
            ("Object.hasOwn({a: 1}, \"a\")", "true"),
            ("Object.hasOwn({a: 1}, \"b\")", "false"),
            ("Object.keys([1])", "ERROR Object.keys expects an object"),
            ("Object.fromEntries([1])", "ERROR Object.fromEntries expects a list of [key, value] pairs"),
            // string and character escapes
            ("\"a\\\"b\"", "a\"b"),
            ("\"a\\\"b\".length", "3"),
            ("\"x\\\"\".length", "2"),
            ("\"\\\"\\\"\"", "\"\""),
            ("\"C:\\\\path\"", "C:\\path"),
            ("\"a\\\\\".length", "2"),
            ("\"a\\r\\n\".length", "3"),
            ("\"a\\r\\n\"[1] == \"\\r\"[0]", "true"),
            ("\"tab\\there\".split(\"\\t\").length", "2"),
            ("\"\\0\".length", "1"),
            ("\"\\b\".length", "1"),
            ("\"\\u0041\\u00e9\"", "Aé"),
            ("\"\\u004\"", "u004"),
            ("'\\''", "'"),
            ("'\\n' == \"\\n\"[0]", "true"),
            // regular expressions
            ("/ab+c/gi", "/ab+c/gi"),
            ("/ab+c/gi.source", "ab+c"),
            ("/ab+c/gi.flags", "gi"),
            ("/a/g.global", "true"),
            ("/a/.global", "false"),
            ("/a/i.ignoreCase", "true"),
            ("/a/.missing", "undefined"),
            ("[/a/g, /b/]", "[/a/g, /b/]"),
            ("/[/]/.test(\"a/b\")", "true"),
            ("/a\\/b/.test(\"a/b\")", "true"),
            ("10 / 2 / 5", "1"),
            ("8 /2/ 2", "2"),
            ("/x/q", "ERROR Invalid regular expression flags 'q' in /x/q"),
            ("/x/gg", "ERROR Invalid regular expression flags 'gg' in /x/gg"),
            ("/^\\d+$/.test(\"123\")", "true"),
            ("/^\\d+$/.test(\"12a\")", "false"),
            ("/b/i.test(\"ABC\")", "true"),
            ("/(\\d+)-(\\d+)/.exec(\"x 12-34 y\")", "[\"12-34\", \"12\", \"34\"]"),
            ("/(\\d+)-(\\d+)/.exec(\"x 12-34 y\").index", "2"),
            ("/(\\d+)/.exec(\"x 12\").input", "x 12"),
            ("/z/.exec(\"abc\")", "null"),
            ("/a(b)?/.exec(\"a\")", "[\"a\", undefined]"),
            ("/a/.exec(\"a\").groups", "undefined"),
            ("/(?<year>\\d{4})-(?<month>\\d{2})/.exec(\"2026-11\").groups.month", "11"),
            ("/(?<y>\\d+)-(\\d+)/.exec(\"1-2\")[1]", "1"),
            ("/(?<y>\\d+)-(\\d+)/.exec(\"1-2\")[2]", "2"),
            ("/(?<c>a)\\k<c>/.test(\"aa\")", "true"),
            ("/(a)\\1/.test(\"aa\")", "true"),
            ("/(?:a)(b)/.exec(\"ab\")[1]", "b"),
            ("/(?<=\\$)\\d+/.exec(\"cost $42\")[0]", "42"),
            ("/(?<!\\$)\\b\\d+/.exec(\"$1 2\")[0]", "2"),
            ("\"a\\nb\".match(/^b/m)[0]", "b"),
            ("\"a\\nb\".match(/^b/)", "null"),
            ("/a.b/s.test(\"a\\nb\")", "true"),
            ("/a.b/.test(\"a\\nb\")", "false"),
            ("\"a1b22c333\".match(/\\d+/g)", "[\"1\", \"22\", \"333\"]"),
            ("\"abc\".match(/\\d/g)", "null"),
            ("\"2026-11-30\".match(/(\\d+)-(\\d+)/)[2]", "11"),
            ("\"a1\".match(/\\d/).length", "1"),
            ("\"a1b2\".matchAll(/[a-z](\\d)/g).map(function(m) { return m[1] + \"@\" + m.index; })", "[\"1@0\", \"2@2\"]"),
            ("\"ab\".matchAll(/a/)", "ERROR matchAll needs a regular expression with the g flag"),
            ("\"hello world\".search(/o/)", "4"),
            ("\"abc\".search(/z/)", "-1"),
            ("\"a.b\".search(\".\")", "0"),
            ("\"a-b_c\".replace(/[-_]/g, \" \")", "a b c"),
            ("\"a-b-c\".replace(/-/, \"+\")", "a+b-c"),
            ("\"John Smith\".replace(/(\\w+) (\\w+)/, \"$2, $1\")", "Smith, John"),
            ("\"2026-11\".replace(/(?<y>\\d+)-(?<m>\\d+)/, \"$<m>/$<y>\")", "11/2026"),
            ("\"abc\".replace(/b/, \"[$&]\")", "a[b]c"),
            ("\"abc\".replace(/b/, \"$`|$'\")", "aa|cc"),
            ("\"abc\".replace(/b/, \"$$\")", "a$c"),
            ("\"abc\".replace(/b/, \"$9\")", "a$9c"),
            ("\"a1b2\".replace(/\\d/g, function(d) { return d * 2; })", "a2b4"),
            ("\"x12\".replace(/(\\d)(\\d)/, function(m, a, b, i) { return [a, b, i].join(\",\"); })", "x1,2,1"),
            ("\"aaa\".replaceAll(/a/g, \"b\")", "bbb"),
            ("\"aaa\".replaceAll(/a/, \"b\")", "ERROR replaceAll needs a regular expression with the g flag"),
            ("\"abc\".replace(\"b\", \"[$&]\")", "a[b]c"),
            ("\"ab\".replaceAll(\"\", \"-\")", "-a-b-"),
            ("\"abc\".replace(\"b\", function(m) { return m.toUpperCase(); })", "aBc"),
            ("\"a1b22c\".split(/\\d+/)", "[\"a\", \"b\", \"c\"]"),
            ("\"a1b\".split(/(\\d)/)", "[\"a\", \"1\", \"b\"]"),
            ("\"abc\".split(/(?:)/)", "[\"a\", \"b\", \"c\"]"),
            ("\"\".split(/x/)", "[\"\"]"),
            ("\"\".split(/(?:)/)", "[]"),
            ("\"a1b\".split(/(x)?\\d/)", "[\"a\", undefined, \"b\"]"),
            ("\"a,b,c\".split(\",\", 2)", "[\"a\", \"b\"]"),
            ("\"a1b2c3\".split(/\\d/, 2)", "[\"a\", \"b\"]"),
            ("RegExp(\"a+b\", \"g\").test(\"aab\")", "true"),
            ("RegExp(\"\\\\d\").source", "\\d"),
            ("RegExp(/x/g).flags", "g"),
            ("RegExp(/x/g, \"i\").flags", "i"),
            ("RegExp(\"a.c\").test(\"abc\")", "true"),
            ("JSON.stringify({r: /x/})", "{\"r\":{}}"),
            // dates
            ("Date(0).toISOString()", "1970-01-01T00:00:00.000Z"),
            ("Date(Date.UTC(2026, 10, 30, 4, 5, 6, 7)).toISOString()", "2026-11-30T04:05:06.007Z"),
            ("Date.UTC(2026, 0, 1)", "1767225600000"),
            ("Date.UTC(2026, 12, 1) == Date.UTC(2027, 0, 1)", "true"),
            ("Date.UTC(2026, 1, 29) == Date.UTC(2026, 2, 1)", "true"),
            ("Date.UTC(2024, 1, 29) == Date.UTC(2024, 2, 1)", "false"),
            ("Date(Date.UTC(99, 0)).getUTCFullYear()", "1999"),
            ("Date(-1).toISOString()", "1969-12-31T23:59:59.999Z"),
            ("Date(Date.UTC(-1, 0, 1)).toISOString()", "-000001-01-01T00:00:00.000Z"),
            ("Date(Date.UTC(12345, 0, 1)).toISOString()", "+012345-01-01T00:00:00.000Z"),
            ("Date(Date.UTC(2026, 10, 30)).getUTCDay()", "1"),
            ("Date(0).getUTCDay()", "4"),
            ("Date(0).toUTCString()", "Thu, 01 Jan 1970 00:00:00 GMT"),
            ("Date(Date(123)).getTime()", "123"),
            ("Date(0).valueOf()", "0"),
            ("isNaN(Date(Number.MAX_INTEGER).getTime())", "true"),
            ("Date(\"2026-11-30\").toISOString()", "2026-11-30T00:00:00.000Z"),
            ("Date(\"2026-11\").toISOString()", "2026-11-01T00:00:00.000Z"),
            ("Date(\"2026-11-30T10:20:30Z\").getUTCHours()", "10"),
            ("Date(\"2026-11-30T10:20:30+05:30\").toISOString()", "2026-11-30T04:50:30.000Z"),
            ("Date(\"2026-11-30T10:20:30.5Z\").getUTCMilliseconds()", "500"),
            ("Date.parse(\"2026-11-30T00:00:00Z\")", "1795996800000"),
            ("Date(\"2026-11-30T10:20\").getHours()", "10"),
            ("Date(\"2026-11-30T10:20\").getMinutes()", "20"),
            ("Date(\"Nov 30 2026 10:20\").getHours()", "10"),
            ("Date(\"Nov 30 2026 10:20\").getMonth()", "10"),
            ("isNaN(Date(\"2026-02-30\").getTime())", "true"),
            ("isNaN(Date(\"2026-13-01\").getTime())", "true"),
            ("isNaN(Date.parse(\"nope\"))", "true"),
            ("Date(\"nonsense\").toString()", "Invalid Date"),
            ("Date(\"nonsense\").toISOString()", "ERROR Invalid time value"),
            ("Date(2026, 10, 30).getFullYear()", "2026"),
            ("Date(2026, 10, 30).getMonth()", "10"),
            ("Date(2026, 10, 30).getDate()", "30"),
            ("Date(2026, 10, 30).getDay()", "1"),
            ("Date(2026, 10, 30, 23, 59, 58, 7).getHours()", "23"),
            ("Date(2026, 10, 30, 23, 59, 58, 7).getSeconds()", "58"),
            ("Date(2026, 10, 30, 23, 59, 58, 7).getMilliseconds()", "7"),
            ("Date(2026, 0, 32).getMonth()", "1"),
            ("Date(2026, 0, 32).getDate()", "1"),
            ("Date(2024, 1, 29).getDate()", "29"),
            ("Date(2026, 10, 30).toDateString()", "Mon Nov 30 2026"),
            ("Date(Date.UTC(2026, 10, 30, 4, 5, 6)) - Date(Date.UTC(2026, 10, 30, 4, 5, 0))", "6000"),
            ("Date(1000) < Date(2000)", "true"),
            ("Date(5) == Date(5)", "false"),
            ("Date(5).getTime() == Date(5).getTime()", "true"),
            ("JSON.stringify({when: Date(0)})", "{\"when\":\"1970-01-01T00:00:00.000Z\"}"),
            ("JSON.stringify(Date(\"bad\"))", "null"),
            ("Date(0).toJSON()", "1970-01-01T00:00:00.000Z"),
            ("Date.now() > 1700000000000", "true"),
            ("Date() - Date.now() < 1000", "true"),
            ("Date", "function Date() { [native code] }"),
            ("Date.missing", "undefined"),
            ("Date(0).missing", "undefined"),
            // Error and its subtypes
            ("Error(\"boom\")", "Error: boom"),
            ("Error(\"boom\").message", "boom"),
            ("Error(\"boom\").name", "Error"),
            ("Error()", "Error"),
            ("Error().message == \"\"", "true"),
            ("Error(42).message", "42"),
            ("TypeError(\"bad\").name", "TypeError"),
            ("RangeError(\"r\").toString()", "RangeError: r"),
            ("SyntaxError(\"s\")", "SyntaxError: s"),
            ("ReferenceError(\"x\")", "ReferenceError: x"),
            ("EvalError(\"e\").name", "EvalError"),
            ("URIError(\"u\").name", "URIError"),
            ("\"Caught: \" + Error(\"x\")", "Caught: Error: x"),
            ("[Error(\"a\"), TypeError()]", "[Error: a, TypeError]"),
            ("Error(\"x\", {cause: 5}).cause", "5"),
            ("Error(\"x\").cause", "undefined"),
            ("Error(\"x\", {}).cause", "undefined"),
            ("Error(\"x\").stack", "undefined"),
            ("JSON.stringify(Error(\"x\"))", "{}"),
            ("Object.keys(Error(\"x\"))", "[]"),
            ("Object.hasOwn(Error(\"x\"), \"message\")", "true"),
            ("Object.hasOwn(Error(), \"message\")", "false"),
            ("Object.hasOwn(Error(\"x\"), \"name\")", "false"),
            ("Error(\"a\") == Error(\"a\")", "false"),
            ("Error", "function Error() { [native code] }"),
            // numbers: division by zero, formatting and conversion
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
            ("1 / 0 > Number.MAX_INTEGER", "true"),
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
            ("\"x\" + [1, 2]", "x[1, 2]"),
            ("{a: 1} + \"\"", "{a: 1}"),
            // division, overflow and equality
            ("6 / 2", "3"),
            ("Number.isInteger(6 / 2)", "true"),
            ("Number.isInteger(7 / 2)", "false"),
            ("1 / 3", "0.3333333333333333"),
            ("[10, 20, 30][4 / 2]", "30"),
            ("[10, 20][3 / 2]", "undefined"),
            ("Math.floor(7 / 2)", "3"),
            ("-6 / 3", "-2"),
            ("Number.MAX_INTEGER + 1", "9223372036854776000"),
            ("Number.MIN_INTEGER - 1", "-9223372036854776000"),
            ("Number.MAX_INTEGER * 2", "18446744073709552000"),
            ("-Number.MIN_INTEGER", "9223372036854776000"),
            ("Number.MIN_INTEGER / -1", "9223372036854776000"),
            ("Number.MIN_INTEGER % -1", "0"),
            ("Math.abs(Number.MIN_INTEGER)", "9223372036854776000"),
            ("99999999999999999999", "100000000000000000000"),
            ("Number.MAX_INTEGER + 1 > 0", "true"),
            ("Number.MAX_INTEGER - 1 + 1", "9223372036854775807"),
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
            // JSON
            ("JSON.stringify({a: 1, b: [true, null, \"x\"]})", "{\"a\":1,\"b\":[true,null,\"x\"]}"),
            ("JSON.stringify({z: 1, a: 2})", "{\"z\":1,\"a\":2}"),
            ("JSON.stringify({1: \"one\"})", "{\"1\":\"one\"}"),
            ("JSON.stringify(\"say \\\"hi\\\"\\n\\ttab\")", "\"say \\\"hi\\\"\\n\\ttab\""),
            ("JSON.stringify('c')", "\"c\""),
            ("JSON.stringify(1.5)", "1.5"),
            ("JSON.stringify(-0.25)", "-0.25"),
            ("JSON.stringify(42)", "42"),
            ("JSON.stringify(Math.pow(10, 21) * 1.0)", "1e+21"),
            ("JSON.stringify(Math.pow(10, 20) * 1.0)", "100000000000000000000"),
            ("JSON.stringify(0.000001)", "0.000001"),
            ("JSON.stringify(0.0000001)", "1e-7"),
            ("JSON.stringify(0.00001234)", "0.00001234"),
            ("JSON.stringify(Number.NaN)", "null"),
            ("JSON.stringify(Number.POSITIVE_INFINITY)", "null"),
            ("JSON.stringify([undefined, function() {}, Math])", "[null,null,null]"),
            ("JSON.stringify({f: function() {}, b: 1})", "{\"b\":1}"),
            ("JSON.stringify(undefined)", "undefined"),
            ("JSON.stringify(function() {})", "undefined"),
            ("JSON.stringify([])", "[]"),
            ("JSON.stringify({})", "{}"),
            ("JSON.stringify(null)", "null"),
            ("JSON.stringify({a: [1, {b: 2}]}, null, 2)", "{\n  \"a\": [\n    1,\n    {\n      \"b\": 2\n    }\n  ]\n}"),
            ("JSON.stringify([], null, 2)", "[]"),
            ("JSON.stringify({a: 1}, null, \"--\")", "{\n--\"a\": 1\n}"),
            ("JSON.stringify([1], null, 20)", "[\n          1\n]"),
            ("JSON.stringify({a: 1, b: 2, c: 3}, [\"a\", \"c\"])", "{\"a\":1,\"c\":3}"),
            ("JSON.stringify({a: 1, b: \"x\"}, function(k, v) { return k == \"b\" ? undefined : v; })", "{\"a\":1}"),
            ("JSON.stringify([1, 2], function(k, v) { return k == \"\" ? v : v * 10; })", "[10,20]"),
            ("JSON.parse(\"[1, 2.5, \\\"x\\\", true, null]\")", "[1, 2.5, \"x\", true, null]"),
            ("JSON.parse(\"{\\\"a\\\": {\\\"b\\\": [1]}}\").a.b[0]", "1"),
            ("JSON.parse(\" 7 \")", "7"),
            ("JSON.parse(\"1.5\")", "1.5"),
            ("JSON.parse(\"1e2\")", "100"),
            ("JSON.parse(\"[1]\")[0] + 1", "2"),
            ("JSON.parse(\"1.0\") == 1", "true"),
            ("JSON.parse(\"12345678901234567890\") > Number.MAX_INTEGER", "true"),
            ("JSON.parse(\"\\\"caf\\\\u00e9\\\"\")", "café"),
            ("JSON.parse(\"{\\\"a\\\": 1, \\\"a\\\": 2}\").a", "2"),
            ("JSON.parse(\"{\\\"a\\\": 1, \\\"b\\\": 2}\", function(k, v) { return k == \"a\" ? v * 10 : v; })", "{a: 10, b: 2}"),
            ("JSON.parse(\"{\\\"a\\\": 1, \\\"b\\\": 2}\", function(k, v) { return k == \"b\" ? undefined : v; })", "{a: 1}"),
            ("JSON", "[JSON]"),
            // built-in array and string methods
            ("[1, 2, 3].map(function(x) { return x * 2; })","[2, 4, 6]"),
            ("[1, 2, 3].map(function(x, i) { return i; })","[0, 1, 2]"),
            ("[1, 2, 3, 4].filter(function(x) { return x % 2 == 0; })","[2, 4]"),
            ("[1, 2, 3].reduce(function(a, b) { return a + b; })","6"),
            ("[1, 2, 3].reduce(function(a, b) { return a + b; }, 10)","16"),
            ("[].reduce(function(a, b) { return a + b; })","ERROR reduce of an empty list with no initial value"),
            ("[5, 1, 10, 2].sort()","[1, 2, 5, 10]"),
            ("[5, 1, 10].sort(function(a, b) { return b - a; })","[10, 5, 1]"),
            ("[\"b\", \"a\", \"c\"].sort()","[\"a\", \"b\", \"c\"]"),
            ("[1, 2, 3].indexOf(2)","1"),
            ("[1, 2].indexOf(3)","-1"),
            ("[1, 2, 1].lastIndexOf(1)","2"),
            ("[1, 2.0].includes(2)","true"),
            ("[1, 2, 3].join(\"-\")","1-2-3"),
            ("[1, null, \"a\"].join()","1,,a"),
            ("[1, 2, 3, 4, 5].slice(1, -1)","[2, 3, 4]"),
            ("[1, 2, 3].slice(-2)","[2, 3]"),
            ("[1, 2, 3].slice(2, 1)","[]"),
            ("[1, 2].concat([3], 4)","[1, 2, 3, 4]"),
            ("[1, 2, 3].find(function(x) { return x > 1; })","2"),
            ("[1, 2, 3].find(function(x) { return x > 5; })","undefined"),
            ("[1, 2, 3].findIndex(function(x) { return x > 1; })","1"),
            ("[1, 2, 3].some(function(x) { return x > 2; })","true"),
            ("[1, 2, 3].every(function(x) { return x > 2; })","false"),
            ("[1, 2, 3].reverse()","[3, 2, 1]"),
            ("[1].missing","undefined"),
            ("\"a,b,c\".split(\",\")","[\"a\", \"b\", \"c\"]"),
            ("\"abc\".split(\"\")","[\"a\", \"b\", \"c\"]"),
            ("\"abc\".split()","[\"abc\"]"),
            ("\"Hello\".toUpperCase()","HELLO"),
            ("\"Hello\".toLowerCase()","hello"),
            ("\"  hi  \".trim()","hi"),
            ("\"  hi\".trimStart()","hi"),
            ("\"hi  \".trimEnd()","hi"),
            ("\"hello\".indexOf(\"l\")","2"),
            ("\"hello\".indexOf('l')","2"),
            ("\"hello\".lastIndexOf(\"l\")","3"),
            ("\"hello\".indexOf(\"z\")","-1"),
            ("\"hello\".includes(\"ell\")","true"),
            ("\"hello\".startsWith(\"he\")","true"),
            ("\"hello\".endsWith(\"lo\")","true"),
            ("\"hello\".slice(1, -1)","ell"),
            ("\"hello\".substring(3, 1)","el"),
            ("\"hello\".charAt(1)","e"),
            ("\"hello\".charAt(9)",""),
            ("\"5\".padStart(3, \"0\")","005"),
            ("\"ab\".padEnd(5, \"xy\")","abxyx"),
            ("\"ab\".repeat(3)","ababab"),
            ("\"a-b-c\".replace(\"-\", \"+\")","a+b-c"),
            ("\"a-b-c\".replaceAll(\"-\", \"+\")","a+b+c"),
            ("\"a\".concat(\"b\", 1)","ab1"),
            ("\" Hello \".trim().toLowerCase().split(\"\").reverse().join(\"\")","olleh"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var a = 1; return a + 1; }","2"), ("{}","none"), ("{ return; }","undefined"), ("{ ; ; return 1; }","1"),
            ("{ var x = 5; if (x > 3) { return 1; } else { return 2; } }","1"),
            ("{ var x = 1; if (x > 3) return 1; else return 2; }","2"),
            ("{ if(true){return 1;}else{return 2;} }","1"),
            ("{ if (true) if (false) return 1; else return 2; return 3; }","2"),
            ("{ if (false) if (true) return 1; else return 2; return 3; }","3"),
            ("{ var x = 0; if (x == 1) return 1; else if (x == 0) return 0; else return 2; }","0"),
            ("{ var x = 5; if (x == 1) return 1; else if (x == 0) return 0; return 9; }","9"),
            ("{ var i = 0; var s = 0; while (i < 5) { s += i; i += 1; } return s; }","10"),
            ("{ var i = 0; while (true) { i += 1; if (i == 3) return i; } }","3"),
            ("{ var s = 0; for (var i = 0; i < 4; i += 1) s += i; return s; }","6"),
            ("{ for (var i = 0; i < 10; i += 1) if (i == 4) return i; return -1; }","4"),
            ("{ function add(a, b) { return a + b; } return add(2, 3); }","5"),
            ("{ function seven() { return 7; } return seven(); }","7"),
            ("{ function f(x) { return x; }; return f(1); }","1"),
            ("{ var f = function() { return 1; }; return f(); }","1"),
            ("{ var f = function(x) { return x * 2; }; return f(21); }","42"),
            ("{ function fact(n) { if (n <= 1) return 1; return n * fact(n - 1); } return fact(5); }","120"),
            ("{ var variable = 3; return variable; }","3"),
            ("{ var returnValue = 4; returnValue = returnValue + 1; return returnValue; }","5"),
            ("{ var iffy = 2; var elsewhere = 3; var fork = 4; var whilst = 1; var truthy = 1; return iffy + elsewhere + fork + whilst + truthy; }","11"),
            ("{ var x = 1; if (x) {} elsewhere = 1; return 0; }","ERROR elsewhere does not exist"),
            ("{ var a = 1; a; 1 + 2; return a; }","1"),
            ("{ var x = 1; return x == 1 ? \"one\" : \"other\"; }","one"),
            ("{ return (function(a) { return a + 1; })(1); }","2"),
            ("{ var f = function() { return args.length; }; return f(1, 2, 3); }","3"),
            ("{ var a = 1; var b = 2; a = b = 5; return a + b; }","10"),
            ("{ var f = function(n) { return n > 0 && g(); }; return f(0); }","false"),
            ("{ var s = \"ab\"; return s.length + s[0]; }","2a"),
            ("{ return 1 }","ERROR Not complete"),
            ("{ var = 1; }","ERROR Not complete"),
            ("{ return true + 1; }","2"),
            // break and continue
            ("{ var i = 0; while (true) { i += 1; if (i == 3) break; } return i; }","3"),
            ("{ var s = 0; for (var i = 0; i < 10; i += 1) { if (i == 4) break; s += i; } return s; }","6"),
            ("{ var s = 0; for (var i = 0; i < 6; i += 1) { if (i % 2 == 0) continue; s += i; } return s; }","9"),
            ("{ var s = 0; var i = 0; while (i < 6) { i += 1; if (i % 2 == 0) continue; s += i; } return s; }","9"),
            ("{ var s = 0; for (var i = 0; i < 5; i += 1) if (i == 2) continue; else s += i; return s; }","8"),
            ("{ var s = 0; for (var i = 0; i < 3; i += 1) { for (var j = 0; j < 3; j += 1) { if (j == 1) break; s += 1; } } return s; }","3"),
            ("{ var s = 0; for (var i = 0; i < 3; i += 1) { { { if (i == 1) continue; } } s += 10; } return s; }","20"),
            ("{ for (var i = 0; i < 5; i += 1) { if (i == 2) return i; continue; } return -1; }","2"),
            ("{ var n = 0; while (true) { n += 1; if (n < 3) { continue; } break; } return n; }","3"),
            ("{ var breakfast = 1; var continued = 2; return breakfast + continued; }","3"),
            ("{ break; }","ERROR 'break' outside a loop"),
            ("{ var f = function() { continue; }; while (true) { f(); } }","ERROR 'continue' outside a loop"),
            ("{ var break = 1; }","ERROR Not complete"),
            // array and object literals
            ("{ var a = [1, 2]; a[2] = 3; return a; }","[1, 2, 3]"),
            ("{ var a = []; a[a.length] = 1; a[a.length] = 2; return a.length; }","2"),
            ("{ var a = [1, 2, 3]; a.length = 1; return a; }","[1]"),
            ("{ var a = [1, 2, 3]; var s = 0; for (var i = 0; i < a.length; i += 1) s += a[i]; return s; }","6"),
            ("{ var o = {}; o.x = 1; o[\"y\"] = 2; return o.x + o.y; }","3"),
            ("{ var o = {a: 1}; return o.missing; }","undefined"),
            ("{ var o = { n: 2, twice: function() { return this.n * 2; } }; return o.twice(); }","4"),
            ("{ var make = function(x) { return {value: x, items: [x, x]}; }; return make(5); }","{value: 5, items: [5, 5]}"),
            ("{ var a = [1]; a[1] = a; return a; }","[1, [...]]"),
            ("{ {}; return 1; }","1"),
            ("{ return {}; }","{}"),
            // built-in array and string methods
            ("{ var a = [1]; var n = a.push(2, 3); return [n, a]; }","[3, [1, 2, 3]]"),
            ("{ var a = [1, 2, 3]; var x = a.pop(); var y = a.shift(); return [x, y, a]; }","[3, 1, [2]]"),
            ("{ var a = []; return [a.pop(), a.shift()]; }","[undefined, undefined]"),
            ("{ var a = [3]; a.unshift(1, 2); return a; }","[1, 2, 3]"),
            ("{ var a = [1, 2, 3, 4]; var r = a.splice(1, 2, \"x\"); return [r, a]; }","[[2, 3], [1, \"x\", 4]]"),
            ("{ var a = [1, 2, 3]; a.splice(-1); return a; }","[1, 2]"),
            ("{ var a = [3, 1, 2]; a.sort(); return a; }","[1, 2, 3]"),
            ("{ var s = 0; [1, 2, 3].forEach(function(x) { s += x; }); return s; }","6"),
            ("{ var count = 0; [1, 2, 3, 4].some(function(x) { count += 1; return x == 2; }); return count; }","2"),
            ("{ var words = \"the quick brown fox\".split(\" \"); return words.map(function(w) { return w.length; }).join(\",\"); }","3,5,5,3"),
            ("{ var people = [{name: \"Ann\", age: 30}, {name: \"Bob\", age: 20}]; return people.sort(function(a, b) { return a.age - b.age; }).map(function(p) { return p.name; }); }","[\"Bob\", \"Ann\"]"),
            ("{ var a = [1]; a.foo(); }","ERROR a.foo is not a function"),
            ("{ var push = [].push; push(1); }","ERROR push called on something that isn't a list"),
            ("{ [1].map(1); }","ERROR map expects a function"),
            // exceptions
            ("{ try { throw \"oops\"; } catch (e) { return e; } }","oops"),
            ("{ try { throw {message: \"bad\", code: 7}; } catch (e) { return e.code; } }","7"),
            ("{ try { throw 42; } catch (e) { return e + 1; } }","43"),
            ("{ try { return 1; } catch (e) { return 2; } }","1"),
            ("{ var r = 0; try { r = 1; } catch (e) { r = 2; } return r; }","1"),
            ("{ try { missing = 1; } catch (e) { return [e.name, e.message]; } }","[\"Error\", \"missing does not exist\"]"),
            ("{ try { [].reduce(function(a, b) { return a; }); } catch (e) { return e.message; } }","reduce of an empty list with no initial value"),
            ("{ var f = function() { throw \"deep\"; }; var g = function() { f(); return 1; }; try { g(); } catch (e) { return e; } }","deep"),
            ("{ try { [1, 2].map(function(x) { if (x == 2) throw x; return x; }); } catch (e) { return e; } }","2"),
            ("{ try { try { throw 1; } catch (e) { throw e + 1; } } catch (e) { return e; } }","2"),
            ("{ try { try { throw 1; } finally { } } catch (e) { return e; } }","1"),
            ("{ try { throw 1; } catch { return \"caught\"; } }","caught"),
            ("{ var log = []; try { log.push(\"try\"); } finally { log.push(\"finally\"); } return log; }","[\"try\", \"finally\"]"),
            ("{ var log = []; var f = function() { try { return \"t\"; } finally { log.push(\"f\"); } }; return [f(), log]; }","[\"t\", [\"f\"]]"),
            ("{ var f = function() { try { return 1; } finally { return 2; } }; return f(); }","2"),
            ("{ var f = function() { try { throw \"x\"; } finally { return \"swallowed\"; } }; return f(); }","swallowed"),
            ("{ try { try { throw \"first\"; } finally { throw \"second\"; } } catch (e) { return e; } }","second"),
            ("{ var log = []; try { try { throw 1; } catch (e) { log.push(\"catch\"); throw 2; } finally { log.push(\"finally\"); } } catch (e) { log.push(e); } return log; }","[\"catch\", \"finally\", 2]"),
            ("{ var n = 0; for (var i = 0; i < 5; i += 1) { try { if (i == 2) break; } finally { n += 1; } } return n; }","3"),
            ("{ var n = 0; for (var i = 0; i < 3; i += 1) { try { continue; } finally { n += 1; } } return n; }","3"),
            ("{ try { throw 1; } catch (e) { } return e; }","undefined"),
            ("{ throw \"uncaught\"; }","ERROR uncaught"),
            ("{ throw {message: \"as error\"}; }","ERROR as error"),
            ("{ var throwable = 1; var tryHard = 2; var catcher = 3; return throwable + tryHard + catcher; }","6"),
            ("{ try { } }","ERROR Not complete"),
            ("{ throw; }","ERROR Not complete"),
            // switch
            ("{ var pick = function(x) { switch (x) { case 1: return \"one\"; case 2: case 3: return \"two or three\"; case \"a\": return \"letter\"; default: return \"other\"; } }; return [pick(1), pick(2), pick(3), pick(\"a\"), pick(9)]; }", "[\"one\", \"two or three\", \"two or three\", \"letter\", \"other\"]"),
            ("{ var pick = function(x) { switch (x) { case 1: return \"one\"; case 2: case 3: return \"two or three\"; case \"a\": return \"letter\"; default: return \"other\"; } }; return pick(1.0); }", "one"),
            ("{ var log = []; switch (1) { case 1: log.push(1); case 2: log.push(2); break; case 3: log.push(3); } return log; }", "[1, 2]"),
            ("{ var log = []; switch (2) { case 1: log.push(1); case 2: log.push(2); case 3: log.push(3); } return log; }", "[2, 3]"),
            ("{ var log = []; switch (5) { default: log.push(\"d\"); case 1: log.push(1); break; case 2: log.push(2); } return log; }", "[\"d\", 1]"),
            ("{ var log = []; switch (2) { default: log.push(\"d\"); case 1: log.push(1); break; case 2: log.push(2); } return log; }", "[2]"),
            ("{ var r = \"none\"; switch (5) { case 1: r = \"one\"; } return r; }", "none"),
            ("{ switch (1) { } return \"empty\"; }", "empty"),
            ("{ switch (1) { case 1: default: } return \"no statements\"; }", "no statements"),
            ("{ var log = []; var f = function(v) { log.push(v); return v; }; switch (2) { case f(1): break; case f(2): break; case f(3): break; } return log; }", "[1, 2]"),
            ("{ var x = 3; switch (x * 2) { case 2 + 4: return \"six\"; } return \"no\"; }", "six"),
            ("{ var n = 0; for (var i = 0; i < 3; i += 1) { switch (i) { case 1: break; default: n += 10; } n += 1; } return n; }", "23"),
            ("{ var n = 0; for (var i = 0; i < 4; i += 1) { switch (i) { case 1: continue; } n += 1; } return n; }", "3"),
            ("{ var n = 0; while (true) { switch (n) { case 3: return n; } n += 1; } }", "3"),
            ("{ var log = []; switch (1) { case 1: for (var i = 0; i < 5; i += 1) { if (i == 2) break; log.push(i); } log.push(\"after\"); } return log; }", "[0, 1, \"after\"]"),
            ("{ switch (1) { case 1: var a = 5; case 2: return a + 1; } }", "6"),
            ("{ switch (1) { case 1: var a = 5; } return a; }", "undefined"),
            ("{ switch (2) { case 1: { var inner = 1; } case 2: return \"ok\"; } }", "ok"),
            ("{ try { switch (1) { case 1: throw \"from case\"; } } catch (e) { return e; } }", "from case"),
            ("{ var defaulted = 1; var cases = 2; var switched = 3; return defaulted + cases + switched; }", "6"),
            ("{ switch (1) { default: return 1; default: return 2; } }", "ERROR A switch can't have more than one default clause"),
            ("{ switch (1) { case 1 return 1; } }", "ERROR Not complete"),
            ("{ switch (1) { case1: return 1; } }", "ERROR Not complete"),
            ("{ var default = 1; }", "ERROR Not complete"),
            ("{ continue; }", "ERROR 'continue' outside a loop"),
            ("{ switch (1) { case 1: continue; } }", "ERROR 'continue' outside a loop"),
            // do-while
            ("{ var i = 0; do { i += 1; } while (i < 3); return i; }", "3"),
            ("{ var n = 0; do { n += 1; } while (false); return n; }", "1"),
            ("{ var log = []; var i = 0; do { log.push(\"body\"); i += 1; } while ((function() { log.push(\"cond\"); return i < 2; })()); return log; }", "[\"body\", \"cond\", \"body\", \"cond\"]"),
            ("{ var i = 0; do i += 2; while (i < 5); return i; }", "6"),
            ("{ var i = 0; do{i += 1;}while(i < 2); return i; }", "2"),
            ("{ var i = 0; do/* c */i += 1; while (i < 2); return i; }", "2"),
            ("{ var i = 0; var s = 0; do { i += 1; if (i == 2) continue; s += i; } while (i < 4); return s; }", "8"),
            ("{ var n = 0; do { n += 1; continue; } while (false); return n; }", "1"),
            ("{ var i = 0; do { i += 1; if (i == 3) break; } while (true); return i; }", "3"),
            ("{ do { return \"r\"; } while (true); }", "r"),
            ("{ var s = 0; var i = 0; do { var j = 0; do { s += 1; j += 1; } while (j < 2); i += 1; } while (i < 3); return s; }", "6"),
            ("{ var i = 0; do { switch (i) { case 1: break; } i += 1; } while (i < 3); return i; }", "3"),
            ("{ var i = 0; do if (i < 10) i += 3; while (i < 5); return i; }", "6"),
            ("{ var i = 0; if (true) do i += 1; while (i < 2); else i = 99; return i; }", "2"),
            ("{ var dox = 0; dox += 1; while (false); return dox; }", "1"),
            ("{ var done = 1; var dot = 2; var double = 3; return done + dot + double; }", "6"),
            ("{ var do = 1; }", "ERROR Not complete"),
            ("{ do { } while (false) }", "ERROR Not complete"),
            ("{ do { } }", "ERROR Not complete"),
            // labelled break and continue
            ("{ var log = []; outer: for (var i = 0; i < 3; i += 1) { for (var j = 0; j < 3; j += 1) { if (j == 1) break outer; log.push([i, j]); } } return log; }", "[[0, 0]]"),
            ("{ var log = []; outer: for (var i = 0; i < 3; i += 1) { for (var j = 0; j < 3; j += 1) { if (j == 1) continue outer; log.push(i * 10 + j); } } return log; }", "[0, 10, 20]"),
            ("{ var i = 0; var n = 0; outer: while (i < 3) { i += 1; var j = 0; while (j < 5) { j += 1; if (j == 2) continue outer; n += 1; } } return n; }", "3"),
            ("{ var n = 0; loop: do { n += 1; if (n == 2) continue loop; if (n == 4) break loop; } while (true); return n; }", "4"),
            ("{ var log = []; block: { log.push(1); break block; log.push(2); } log.push(3); return log; }", "[1, 3]"),
            ("{ var r = 0; check: if (true) { r = 1; break check; r = 2; } return r; }", "1"),
            ("{ var log = []; s: switch (1) { case 1: for (var i = 0; i < 3; i += 1) { if (i == 1) break s; log.push(i); } log.push(\"no\"); } log.push(\"after\"); return log; }", "[0, \"after\"]"),
            ("{ var n = 0; loop: for (var i = 0; i < 5; i += 1) { switch (i) { case 2: break loop; } n += 1; } return n; }", "2"),
            ("{ var n = 0; loop: for (var i = 0; i < 3; i += 1) { switch (i) { case 1: break; } n += 1; } return n; }", "3"),
            ("{ var n = 0; a: b: for (var i = 0; i < 5; i += 1) { if (i == 1) continue a; if (i == 3) break b; n += 1; } return n; }", "2"),
            ("{ var log = []; outer: for (var i = 0; i < 3; i += 1) { try { if (i == 1) break outer; } finally { log.push(i); } } return log; }", "[0, 1]"),
            ("{ var n = 0; a: for (var i = 0; i < 2; i += 1) { n += 1; } a: for (var i = 0; i < 2; i += 1) { n += 10; break a; } return n; }", "12"),
            ("{ var a = 1; a: 2; return a; }", "1"),
            ("{ if (true) a: if (false) return 1; else return 2; return 3; }", "2"),
            ("{ var breakout = 1; breakout; continued: { breakout = 2; } return breakout; }", "2"),
            ("{ break nowhere; }", "ERROR 'break nowhere' doesn't match an enclosing label"),
            ("{ for (var i = 0; i < 2; i += 1) { continue nowhere; } }", "ERROR 'continue nowhere' doesn't match an enclosing label"),
            ("{ a: { continue a; } }", "ERROR 'continue a' must refer to a loop"),
            ("{ a: for (var i = 0; i < 2; i += 1) { var f = function() { break a; }; f(); } }", "ERROR 'break a' doesn't match an enclosing label"),
            ("{ var: for (;;) {} }", "ERROR Not complete"),
            // number methods, Math, Number, Object and global functions
            ("{ var o = {a: 1}; Object.assign(o, {b: 2}, {a: 3}); return o; }", "{a: 3, b: 2}"),
            ("{ var o = {a: 1, b: 2, c: 3}; o.b = undefined; o.d = 4; return Object.keys(o); }", "[\"a\", \"c\", \"d\"]"),
            ("{ var total = 0; Object.entries({a: 1, b: 2}).forEach(function(e) { total += e[1]; }); return total; }", "3"),
            ("{ var counts = {}; [\"a\", \"b\", \"a\"].forEach(function(w) { counts[w] = (Object.hasOwn(counts, w) ? counts[w] : 0) + 1; }); return counts; }", "{a: 2, b: 1}"),
            ("{ var f = function(x) { return Math.abs(x); }; return f(-4); }", "4"),
            ("{ return [3, 1, 2].map(function(x) { return x.toFixed(1); }).join(\" \"); }", "3.0 1.0 2.0"),
            ("{ var n = 255; return n.toString(16).toUpperCase().padStart(4, \"0\"); }", "00FF"),
            ("{ var Math = {max: function() { return \"mine\"; }}; return Math.max(1, 2); }", "mine"),
            ("{ var f = function() { var parseInt = 5; return parseInt; }; return [f(), parseInt(\"6\")]; }", "[5, 6]"),
            ("{ Math.PI = 3; }", "ERROR Math is read-only"),
            ("{ Math = 1; }", "ERROR Math is built in and can't be assigned; declare it with var to shadow it"),
            ("{ missing = 1; }", "ERROR missing does not exist"),
            // JSON
            ("{ var keys = []; JSON.parse(\"{\\\"a\\\": [1, 2], \\\"b\\\": 3}\", function(k, v) { keys.push(k); return v; }); return keys; }", "[\"0\", \"1\", \"a\", \"b\", \"\"]"),
            ("{ var data = {name: \"Ann\", tags: [\"a\", \"b\"], age: 30, ratio: 0.5, ok: true, none: null}; return JSON.parse(JSON.stringify(data)); }", "{name: \"Ann\", tags: [\"a\", \"b\"], age: 30, ratio: 0.5, ok: true, none: null}"),
            ("{ var a = []; a.push(a); try { JSON.stringify(a); } catch (e) { return e.message; } }", "JSON.stringify can't convert a circular structure"),
            ("{ var shared = {x: 1}; return JSON.stringify([shared, shared]); }", "[{\"x\":1},{\"x\":1}]"),
            ("{ try { JSON.parse(\"{a: 1}\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ try { JSON.parse(\"[1,]\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ try { JSON.parse(\"// comment\\n1\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ try { JSON.parse(\"\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ var JSON = 1; return JSON; }", "1"),
            // regular expressions
            ("{ var r = /a/g; var s = \"aXa\"; return [r.test(s), r.lastIndex, r.test(s), r.lastIndex, r.test(s), r.lastIndex]; }", "[true, 1, true, 3, false, 0]"),
            ("{ var r = /\\d/g; var s = \"a1b2c3\"; var found = []; var m = r.exec(s); while (m != null) { found.push(m[0] + \"@\" + m.index); m = r.exec(s); } return found; }", "[\"1@1\", \"2@3\", \"3@5\"]"),
            ("{ var r = /a/y; var first = r.test(\"ba\"); var after = r.lastIndex; r.lastIndex = 1; return [first, after, r.test(\"ba\"), r.lastIndex]; }", "[false, 0, true, 2]"),
            ("{ var r = /a/; r.test(\"a\"); return r.lastIndex; }", "0"),
            ("{ var results = []; for (var i = 0; i < 2; i += 1) { var r = /a/g; results.push(r.test(\"a\")); } return results; }", "[true, true]"),
            ("{ var r = /a/g; r.test(\"a\"); \"aa\".match(r); return r.lastIndex; }", "0"),
            ("{ try { /(/.test(\"x\"); } catch (e) { return e.message.startsWith(\"Invalid regular expression /(/\"); } }", "true"),
            ("{ try { RegExp(\"[\"); } catch (e) { return e.message.startsWith(\"Invalid regular expression\"); } }", "true"),
            ("{ var r = /a/; r.source = \"b\"; }", "ERROR Only lastIndex can be set on a regular expression"),
            ("{ var a = 6; return [a / 2 / 3, /2/.test(\"2\")]; }", "[1, true]"),
            ("{ var x = 6 / 2; /* c */ var r = /b/; return [x, r.test(\"b\")]; }", "[3, true]"),
            ("{ /x/.test(\"x\"); return 1; }", "1"),
            ("{ var words = \"The quick brown fox\".split(/\\s+/); return words.filter(function(w) { return /^[a-z]/.test(w); }); }", "[\"quick\", \"brown\", \"fox\"]"),
            // dates
            ("{ var d = Date(Date.UTC(2026, 0, 31)); d.setUTCMonth(1); return d.toISOString(); }", "2026-03-03T00:00:00.000Z"),
            ("{ var d = Date(Date.UTC(2026, 10, 30)); d.setUTCDate(d.getUTCDate() + 2); return d.toISOString(); }", "2026-12-02T00:00:00.000Z"),
            ("{ var d = Date(0); d.setUTCHours(25, 30); return d.toISOString(); }", "1970-01-02T01:30:00.000Z"),
            ("{ var d = Date(0); var r = d.setUTCFullYear(2000, 1, 29); return [r == d.getTime(), d.toISOString()]; }", "[true, \"2000-02-29T00:00:00.000Z\"]"),
            ("{ var d = Date(0); d.setUTCMinutes(90); d.setUTCSeconds(-1); return d.toISOString(); }", "1970-01-01T01:29:59.000Z"),
            ("{ var d = Date(0); d.setTime(86400000); return d.getUTCDate(); }", "2"),
            ("{ var d = Date(\"bad\"); d.setUTCFullYear(2001); return d.toISOString(); }", "2001-01-01T00:00:00.000Z"),
            ("{ var d = Date(\"bad\"); return isNaN(d.setUTCHours(1)); }", "true"),
            ("{ var d = Date(2026, 5, 15, 12); d.setHours(8); return [d.getHours(), d.getDate()]; }", "[8, 15]"),
            ("{ var d = Date(2026, 5, 15); d.setDate(0); return [d.getMonth(), d.getDate()]; }", "[4, 31]"),
            ("{ var d = Date(2026, 11, 31); d.setDate(d.getDate() + 1); return [d.getFullYear(), d.getMonth(), d.getDate()]; }", "[2027, 0, 1]"),
            ("{ var d = Date(2026, 0, 15); d.setMonth(1, 3); return [d.getMonth(), d.getDate()]; }", "[1, 3]"),
            ("{ var ds = [Date(3000), Date(1000), Date(2000)]; return ds.sort(function(a, b) { return a - b; }).map(function(d) { return d.getTime(); }); }", "[1000, 2000, 3000]"),
            ("{ return [Date(3), Date(1)].sort().map(function(d) { return d.getTime(); }); }", "[1, 3]"),
            ("{ Date(0).x = 1; }", "ERROR Dates have no settable properties; use the set methods"),
            ("{ var f = Date(0).getTime; f(); }", "ERROR getTime called on something that isn't a date"),
            ("{ var Date = 5; return Date; }", "5"),
            // Error and its subtypes
            ("{ try { throw Error(\"boom\"); } catch (e) { return [e.name, e.message]; } }", "[\"Error\", \"boom\"]"),
            ("{ try { throw RangeError(\"r\"); } catch (e) { return e.name == \"RangeError\" ? \"range\" : \"other\"; } }", "range"),
            ("{ function ValidationError(message) { var e = Error(message); e.name = \"ValidationError\"; return e; } try { throw ValidationError(\"bad input\"); } catch (e) { return e.toString(); } }", "ValidationError: bad input"),
            ("{ var e = Error(\"a\"); e.message = \"b\"; return e.toString(); }", "Error: b"),
            ("{ var e = Error(\"x\"); e.code = 42; return [JSON.stringify(e), Object.keys(e), e.code]; }", "[\"{\\\"code\\\":42}\", [\"code\"], 42]"),
            ("{ var e = Error(\"x\"); e.code = 42; e.code = undefined; return Object.keys(e); }", "[]"),
            ("{ try { try { throw Error(\"inner\"); } catch (e) { throw Error(\"outer\", {cause: e}); } } catch (e) { return [e.message, e.cause.message]; } }", "[\"outer\", \"inner\"]"),
            ("{ try { missing = 1; } catch (e) { return e.toString(); } }", "Error: missing does not exist"),
            ("{ try { null.x(); } catch (e) { return e.name; } }", "Error"),
            ("{ throw TypeError(\"nope\"); }", "ERROR nope"),
            ("{ throw Error(); }", "ERROR Error"),
            ("{ var Error = 1; return Error; }", "1"),
            // keywords as whole words
            ("{ return(1 + 2); }", "3"),
            ("{ var x = 1; return-x; }", "-1"),
            ("{ return\"s\"; }", "s"),
            ("{ return[1, 2]; }", "[1, 2]"),
            ("{ return{a: 1}; }", "{a: 1}"),
            ("{ try { throw(Error(\"p\")); } catch(e) { return e.message; } }", "p"),
            ("{ switch (1) { case(1): return \"one\"; } }", "one"),
            ("{ switch (\"a\") { case\"a\": return \"letter\"; } }", "letter"),
            ("{ if(true)return 1;else return 2; }", "1"),
            ("{ if(false){return 1;}else{return 2;} }", "2"),
            ("{ var i = 0; do{i += 1;}while(i < 3); return i; }", "3"),
            ("{ outer: for(var i = 0; i < 3; i += 1) { if(i == 1) break outer; } return 1; }", "1"),
            ("{ return!false; }", "true"),
            ("{ return/* why */1; }", "1"),
            ("{ var doubled = 1; var casement = 2; var defaults = 3; var nullable = 4; var trueish = 5; var catcher = 6; var tryst = 7; var finallyDone = 8; var switcher = 9; var undefinedish = 10; var functional = 11; return doubled + casement + defaults + nullable + trueish + catcher + tryst + finallyDone + switcher + undefinedish + functional; }", "66"),
            ("{ var forEachDone = 1; var whileLoop = 2; var ifs = 3; var elsewise = 4; return forEachDone + whileLoop + ifs + elsewise; }", "10"),
            ("{ var returnx = 5; returnx; return returnx; }", "5"),
            ("{ var x = 1; if (x) {} elsex = 2; }", "ERROR elsex does not exist"),
            ("{ var breakout = 1; for (var i = 0; i < 2; i += 1) { breakout; } return breakout; }", "1"),
            // recursion limit, logical and compound assignment
            ("{ var f = function(n) { return n == 0 ? 0 : 1 + f(n - 1); }; try { return f(1000000); } catch (e) { return [e.name, e.message]; } }", "[\"RangeError\", \"Maximum call stack size exceeded\"]"),
            ("{ var f = function(n) { return n == 0 ? 0 : 1 + f(n - 1); }; try { f(1000000); } catch (e) { } return f(500); }", "500"),
            ("{ var f = function(n) { return [n].map(function(x) { return f(x + 1); })[0]; }; try { f(0); } catch (e) { return e.name; } }", "RangeError"),
            ("{ var o = { loop: function() { return this.loop(); } }; try { o.loop(); } catch (e) { return e.message; } }", "Maximum call stack size exceeded"),
            ("{ var f = function(n) { return n == 0 ? 0 : 1 + f(n - 1); }; return f(1000); }", "1000"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = 0; a &&= f(); return [a, calls]; }", "[0, 0]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = 1; a &&= f(); return [a, calls]; }", "[5, 1]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = 1; a ||= f(); return [a, calls]; }", "[1, 0]"),
            ("{ var calls = 0; var f = function() { calls += 1; return 5; }; var a = null; a ||= f(); return [a, calls]; }", "[5, 1]"),
            ("{ var o = {}; o.x ||= \"default\"; o.x ||= \"other\"; return o.x; }", "default"),
            ("{ var a = 0; return [a ||= 7, a]; }", "[7, 7]"),
            ("{ var a = \"keep\"; return [a &&= \"\", a]; }", "[\"\", \"\"]"),
            ("{ var a = 5; a -= 2; a *= 3; a /= 2; a %= 3; return a; }", "1.5"),
            ("{ var a = 6; a &= 3; a |= 8; a ^= 1; a <<= 2; a >>= 1; return a; }", "22"),
            ("{ var a = 4; a /= 0; return a; }", "Infinity"),
            ("{ var a = [1, 2]; a[0] += 10; a[1] *= 3; return a; }", "[11, 6]"),
            ("{ var s = \"a\"; s += 1; s += true; return s; }", "a1true"),
            ("{ try { return undefined + 1; } catch (e) { return \"threw\"; } }", "NaN"),
            ("{ var Infinity = 5; return Infinity; }", "5"),
            // equality, hoisting, closures in loops and detached methods
            ("{ var a = [1]; return [a === a, a == a, a === [1]]; }", "[true, true, false]"),
            ("{ var a = Number.MAX_INTEGER; a += 1; return a > 0; }", "true"),
            ("{ switch (\"1\") { case 1: return \"number\"; case \"1\": return \"string\"; } }", "string"),
            ("{ switch (1) { case \"1\": return \"loose\"; default: return \"strict\"; } }", "strict"),
            ("{ return f(); function f() { return 1; } }", "1"),
            ("{ return isEven(10); function isEven(n) { return n == 0 ? true : isOdd(n - 1); } function isOdd(n) { return n == 0 ? false : isEven(n - 1); } }", "true"),
            ("{ var r = 0; { r = g(); function g() { return 5; } } return r; }", "5"),
            ("{ { function h() { return 1; } } return h; }", "undefined"),
            ("{ function get() { return x; } var x = 5; return get(); }", "5"),
            ("{ var outer = function() { return inner(); function inner() { return 7; } }; return outer(); }", "7"),
            ("{ function d() { } function d() { } }", "ERROR d already declared"),
            ("{ var fs = []; for (var i = 0; i < 3; i += 1) { fs.push(function() { return i; }); } return fs.map(function(f) { return f(); }); }", "[3, 3, 3]"),
            ("{ var fs = []; for (var i = 0; i < 3; i += 1) { fs.push((function(j) { return function() { return j; }; })(i)); } return fs.map(function(f) { return f(); }); }", "[0, 1, 2]"),
            ("{ var o = { name: \"o\", f: function() { return this; } }; var g = o.f; return [o.f() === o, g()]; }", "[true, undefined]"),
        };

        // Run through Interpreter.Run, which adds the trailing newline a final line comment needs.
        private static readonly (string Source, string Expected)[] commentedPrograms =
        {
            ("{ // set up\n var a = 1; // one\n return a; }", "1"),
            ("{ // return 5;\n return 1; }", "1"),
            ("{ /* return 5; */ return 1; }", "1"),
            ("{ return 1; } // trailing comment with no newline", "1"),
            ("{ return 1; } /* end */", "1"),
            ("// leading comment\n{ return 1; }", "1"),
            ("{ // windows line ending\r\n return 1; }", "1"),
            ("{ /* block */ var a = /* inline */ 2; return a * /* x */ 3; }", "6"),
            ("{ /* multi\n line\n comment */ return 1; }", "1"),
            ("{ /** stars **/ return 1; }", "1"),
            ("{ /* a * b / c */ return 1; }", "1"),
            ("{ return \"http://example.com\"; }", "http://example.com"),
            ("{ return \"/* not a comment */\"; }", "/* not a comment */"),
            ("{ var a = 6; return a /2 / 3; }", "1"),
            ("{ return/* why */1; }", "1"),
            ("{ var/*c*/x = 2; return x; }", "2"),
            ("{ if (false) { } else // note\n return 2; }", "2"),
            ("{ var f = function(a, // first\n b) { return a + b; }; return f(1, 2); }", "3"),
            ("{ return [1, // one\n 2]; }", "[1, 2]"),
            ("{ return {a: 1 /* first */, b: 2}; }", "{a: 1, b: 2}"),
            ("{ /* unterminated return 1; }", "ERROR Not complete"),
            ("{ /* a */ return 1; */ }", "ERROR Not complete"),
            ("{ / / not a comment\n return 1; }", "ERROR Not complete"),
        };

        public static IEnumerable<object[]> CommentedPrograms => commentedPrograms.Select(test => new object[] { test.Source, test.Expected });

        public static IEnumerable<object[]> Expressions => expressions.Select(test => new object[] { test.Source, test.Expected });
        public static IEnumerable<object[]> Programs => programs.Select(test => new object[] { test.Source, test.Expected });

        private static string Show(IValue? value) => value switch
        {
            null => "none",
            BooleanValue boolean => boolean.Value ? "true" : "false",
            _ => value.ToString() ?? "?",
        };

        private static string Evaluate(string source)
        {
            try { return Show(Parser.Parse<IResolvable>(source).Resolve(new Context())); }
            catch (Exception exception) { return "ERROR " + exception.Message; }
        }

        private static string Run(string source)
        {
            try
            {
                Context context = new Context();
                Parser.Parse<Block>(source).Run(context);
                return Show(context.Return);
            }
            catch (Exception exception) { return "ERROR " + exception.Message; }
        }

        [Theory]
        [MemberData(nameof(Expressions))]
        public void EvaluatesExpressions(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        [Theory]
        [MemberData(nameof(Programs))]
        public void RunsPrograms(string source, string expected) => Assert.Equal(expected, Run(source));

        [Theory]
        [MemberData(nameof(CommentedPrograms))]
        public void IgnoresComments(string source, string expected)
        {
            string actual;
            try { actual = Show(Interpreter.Run(source)); }
            catch (Exception exception) { actual = "ERROR " + exception.Message; }
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void EvaluatesExpressionsWithComments()
        {
            Assert.Equal(new IntegerValue(3), Interpreter.Evaluate("1 + 2 // three"));
        }

        [Fact]
        public void LineCommentOnLastLineNeedsNewlineWithoutInterpreter()
        {
            // A line comment includes its newline, so it can't end early and expose the rest of the line as code.
            Assert.ThrowsAny<Exception>(() => Parser.Parse<Block>("{ return 1; } // no newline"));
            Assert.NotNull(Parser.Parse<Block>("{ return 1; } // newline\n"));
        }

        [Fact]
        public void CallsDotNetMethodsAndProperties()
        {
            StringBuilder builder = new StringBuilder();
            Context context = new Context();
            context.Add("sb", ValueWrapper.Wrap(builder));

            Parser.Parse<Block>("{ sb.Append(\"hi \"); sb.Append(42); sb.Capacity = 64; return sb.Length; }").Run(context);

            Assert.Equal("hi 42", builder.ToString());
            Assert.Equal(64, builder.Capacity);
            Assert.Equal(new IntegerValue(5), context.Return);
        }

        [Fact]
        public void UncaughtThrowReachesHostWithValue()
        {
            ScriptException exception = Assert.Throws<ScriptException>(() =>
                Parser.Parse<Block>("{ throw {message: \"boom\", code: 3}; }").Run(new Context()));

            Assert.Equal("boom", exception.Message);
            Assert.Equal(new IntegerValue(3), exception.Value[new StringValue("code")]);
        }

        [Fact]
        public void CatchesDotNetExceptions()
        {
            Context context = new Context();
            context.Add("list", ValueWrapper.Wrap(new List<int>()));

            Parser.Parse<Block>("{ try { list.RemoveAt(5); } catch (e) { return e.name; } }").Run(context);

            Assert.Equal(new StringValue("ArgumentOutOfRangeException"), context.Return);
        }

        [Fact]
        public void StringifiesDotNetObjects()
        {
            Context context = new Context();
            context.Add("list", ValueWrapper.Wrap(new List<int> { 1, 2, 3 }));
            context.Add("dict", ValueWrapper.Wrap(new Dictionary<string, int> { ["a"] = 1 }));
            // .NET dates become script dates, which JSON writes as ISO strings in UTC.
            context.Add("date", ValueWrapper.Wrap(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)));

            IValue result = Interpreter.Run("{ return JSON.stringify({list: list, dict: dict, date: date}); }", context);

            Assert.Equal(new StringValue("{\"list\":[1,2,3],\"dict\":{\"a\":1},\"date\":\"2026-01-02T03:04:05.000Z\"}"), result);
        }

        [Fact]
        public void RunawayRegexTimesOut()
        {
            // Catastrophic backtracking is stopped by the match timeout rather than hanging the host.
            IValue result = Interpreter.Run("{ try { /(a+)+$/.test(\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!\"); return \"finished\"; } catch (e) { return e.name; } }");
            Assert.Equal(new StringValue("RegexMatchTimeoutException"), result);
        }

        [Fact]
        public void LocalDateFormatsMatchHostTimeZone()
        {
            // These depend on the machine's time zone, so the expected values come from .NET's own conversion.
            long time = new DateTimeOffset(2026, 11, 30, 4, 5, 6, TimeSpan.Zero).ToUnixTimeMilliseconds();
            DateTimeOffset local = DateTimeOffset.FromUnixTimeMilliseconds(time).ToLocalTime();
            TimeSpan offset = local.Offset;
            string zoneName = TimeZoneInfo.Local.IsDaylightSavingTime(local) ? TimeZoneInfo.Local.DaylightName : TimeZoneInfo.Local.StandardName;
            string expected = local.ToString("ddd MMM dd yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
                + " GMT" + (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString("hhmm") + " (" + zoneName + ")";

            Context context = new Context();
            context.Add("time", new IntegerValue(time));
            IValue result = Interpreter.Run("{ var d = Date(time); return [d.toString(), d.getTimezoneOffset(), d.getHours(), \"\" + d]; }", context);

            ListValue list = Assert.IsType<ListValue>(result);
            Assert.Equal(new StringValue(expected), list[0]);
            Assert.Equal(new IntegerValue((long)-offset.TotalMinutes), list[1]);
            Assert.Equal(new IntegerValue(local.Hour), list[2]);
            Assert.Equal(new StringValue(expected), list[3]);
        }

        [Fact]
        public void ConvertsDatesToAndFromDotNet()
        {
            Context context = new Context();
            context.Add("offsetDate", ValueWrapper.Wrap(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2))));
            context.Add("utcDate", ValueWrapper.Wrap(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)));
            context.Add("probe", ValueWrapper.Wrap(new DateProbe()));

            IValue result = Interpreter.Run(@"{
                var d = Date(Date.UTC(2026, 0, 2, 3, 4, 5));
                return [offsetDate.toISOString(), utcDate.getUTCHours(), probe.Describe(d), probe.Year(d)];
            }", context);

            Assert.Equal("[\"2026-01-02T01:04:05.000Z\", 3, \"2026-01-02T03:04:05.0000000Z\", 2026]", result.ToString());
        }

        private class DateProbe
        {
            public string Describe(DateTime date) => date.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            public int Year(DateTimeOffset date) => date.Year;
        }

        [Fact]
        public void UncaughtErrorReachesHost()
        {
            ScriptException exception = Assert.Throws<ScriptException>(() => Interpreter.Run("{ throw RangeError(\"too big\"); }"));

            Assert.Equal("too big", exception.Message);
            ErrorValue error = Assert.IsType<ErrorValue>(exception.Value);
            Assert.Equal("RangeError", error.Name);
            Assert.Null(exception.InnerException);
        }

        [Fact]
        public void RethrownDotNetExceptionKeepsOriginal()
        {
            Context context = new Context();
            context.Add("list", ValueWrapper.Wrap(new List<int>()));

            ScriptException exception = Assert.Throws<ScriptException>(() =>
                Interpreter.Run("{ try { list.RemoveAt(5); } catch (e) { throw e; } }", context));

            Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);
            Assert.Equal("ArgumentOutOfRangeException", Assert.IsType<ErrorValue>(exception.Value).Name);
        }

        [Fact]
        public void UncaughtRunawayRecursionReachesHostAsRangeError()
        {
            ScriptException exception = Assert.Throws<ScriptException>(() =>
                Interpreter.Run("{ var f = function() { return f(); }; return f(); }"));

            Assert.Equal("Maximum call stack size exceeded", exception.Message);
            Assert.Equal("RangeError", Assert.IsType<ErrorValue>(exception.Value).Name);
        }

        [Fact]
        public void RecursionLimitAdaptsToSmallThreadStacks()
        {
            // The guard checks the remaining stack rather than counting calls, so a host thread with a small stack is
            // protected too. Before the guard, this crashed the test process.
            string? outcome = null;
            Thread thread = new Thread(() =>
            {
                try { outcome = Interpreter.Run("{ var f = function(n) { return 1 + f(n + 1); }; return f(0); }").ToString(); }
                catch (ScriptException exception) { outcome = exception.Message; }
            }, 256 * 1024);
            thread.Start();
            thread.Join();

            Assert.Equal("Maximum call stack size exceeded", outcome);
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

        [Fact]
        public void ParsesLongPrograms()
        {
            // Whitespace ambiguity used to double the number of parse paths with every statement.
            string source = "{ var x = 0; " + string.Concat(Enumerable.Repeat("x = x + 1 * 2; ", 100)) + "return x; }";
            Assert.Equal("200", Run(source));
        }
    }
}

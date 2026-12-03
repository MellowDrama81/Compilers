using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>JSON.parse and JSON.stringify.</summary>
    public class JsonTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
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
            ("JSON.parse(\"12345678901234567890\") > Number.MAX_SAFE_INTEGER", "true"),
            ("JSON.parse(\"12345678901234567890\")", "12345678901234567000"),
            ("JSON.parse(\"\\\"caf\\\\u00e9\\\"\")", "café"),
            ("JSON.parse(\"{\\\"a\\\": 1, \\\"a\\\": 2}\").a", "2"),
            ("JSON.parse(\"{\\\"a\\\": 1, \\\"b\\\": 2}\", function(k, v) { return k == \"a\" ? v * 10 : v; })", "{a: 10, b: 2}"),
            ("JSON.parse(\"{\\\"a\\\": 1, \\\"b\\\": 2}\", function(k, v) { return k == \"b\" ? undefined : v; })", "{a: 1}"),
            ("JSON", "[JSON]"),
            // Map and Set
            ("JSON.stringify(Set([1, \"a\", 1]))", "[1,\"a\"]"),
            ("JSON.stringify(Set())", "[]"),
            ("JSON.stringify(Map([[\"a\", 1], [\"b\", [2]]]))", "{\"a\":1,\"b\":[2]}"),
            ("JSON.stringify(Map())", "{}"),
            ("JSON.stringify(Map([[1, \"one\"], [\"two\", 2]]))", "[[1,\"one\"],[\"two\",2]]"),
            ("JSON.stringify(Map([[{a: 1}, 2]]))", "[[{\"a\":1},2]]"),
            ("JSON.stringify(Map([[\"abc\"[0], 1]]))", "{\"a\":1}"),
            ("JSON.stringify({tags: Set([\"x\"]), counts: Map([[\"x\", 1]])})", "{\"tags\":[\"x\"],\"counts\":{\"x\":1}}"),
            ("JSON.stringify(Map([[\"a\", Set([1])]]), null, 2)", "{\n  \"a\": [\n    1\n  ]\n}"),
            ("JSON.stringify(Set([1, 2]), function(k, v) { return k == \"1\" ? undefined : v; })", "[1,null]"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var keys = []; JSON.parse(\"{\\\"a\\\": [1, 2], \\\"b\\\": 3}\", function(k, v) { keys.push(k); return v; }); return keys; }", "[\"0\", \"1\", \"a\", \"b\", \"\"]"),
            ("{ var data = {name: \"Ann\", tags: [\"a\", \"b\"], age: 30, ratio: 0.5, ok: true, none: null}; return JSON.parse(JSON.stringify(data)); }", "{name: \"Ann\", tags: [\"a\", \"b\"], age: 30, ratio: 0.5, ok: true, none: null}"),
            ("{ var a = []; a.push(a); try { JSON.stringify(a); } catch (e) { return e.message; } }", "JSON.stringify can't convert a circular structure"),
            ("{ var shared = {x: 1}; return JSON.stringify([shared, shared]); }", "[{\"x\":1},{\"x\":1}]"),
            ("{ try { JSON.parse(\"{a: 1}\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ try { JSON.parse(\"[1,]\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ try { JSON.parse(\"// comment\\n1\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ try { JSON.parse(\"\"); } catch (e) { return e.message.startsWith(\"Invalid JSON\"); } }", "true"),
            ("{ var JSON = 1; return JSON; }", "1"),
            // Map and Set
            ("{ var m = Map(); m.set(\"self\", m); try { JSON.stringify(m); } catch (e) { return e.message; } }", "JSON.stringify can't convert a circular structure"),
            ("{ var s = Set(); s.add([s]); try { JSON.stringify(s); } catch (e) { return e.message; } }", "JSON.stringify can't convert a circular structure"),
            ("{ var shared = Set([1]); return JSON.stringify([shared, shared]); }", "[[1],[1]]"),
            ("{ var data = JSON.parse(\"{\\\"tags\\\": [\\\"a\\\", \\\"b\\\", \\\"a\\\"]}\", function(k, v) { return k == \"tags\" ? Set(v) : v; }); return [data.tags.size, data.tags.has(\"b\")]; }", "[2, true]"),
            ("{ var m = Map([[\"a\", 1], [\"b\", 2]]); var back = Map(JSON.parse(JSON.stringify(m))); return [back.get(\"a\"), back.size]; }", "[1, 2]"),
            ("{ var m = Map([[1, \"one\"]]); var back = Map(JSON.parse(JSON.stringify(m))); return back.get(1); }", "one"),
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
    }
}

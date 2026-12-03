using Mellow.Compilers;
using Mellow.EcmaScript.External;
using Mellow.EcmaScript.Values;
using System.Text;
using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>Literals: arrays, objects, and string and character escapes.</summary>
    public class LiteralTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            ("[1, 2, 3]","[1, 2, 3]"), ("[]","[]"), ("[1, \"a\", 'c', true, null]","[1, \"a\", \"c\", true, null]"), ("[1, 2,]","[1, 2]"),
            ("[1, [2, 3]][1][0]","2"), ("[1, 2, 3].length","3"), ("[1 + 1, 2 * 3]","[2, 6]"), ("[,]","ERROR Not complete"),
            ("{a: 1, \"b c\": 2, 3: true}","{a: 1, b c: 2, 3: true}"), ("{}","{}"), ("{a: 1, b: 2,}","{a: 1, b: 2}"),
            ("{a: 1}.a","1"), ("{a: {b: 2}}.a.b","2"), ("{a: [1, {b: \"x\"}]}","{a: [1, {b: \"x\"}]}"), ("{1: \"one\"}[1]","one"),
            ("{if: 1}","{if: 1}"), ("{\"if\": 1}","{if: 1}"), ("{if: 1}.if","1"),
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
        };

        private static readonly (string Source, string Expected)[] programs =
        {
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
            ("{ var $value = 2; var return$value = 7; return$value; return return$value; }","7"),
        };

        public static IEnumerable<object[]> Expressions => Cases(expressions);

        [Theory]
        [MemberData(nameof(Expressions))]
        public void Evaluates(string source, string expected) => Assert.Equal(expected, Evaluate(source));

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));
    }
}

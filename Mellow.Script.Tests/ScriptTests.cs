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
        };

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
        public void ParsesLongPrograms()
        {
            // Whitespace ambiguity used to double the number of parse paths with every statement.
            string source = "{ var x = 0; " + string.Concat(Enumerable.Repeat("x = x + 1 * 2; ", 100)) + "return x; }";
            Assert.Equal("200", Run(source));
        }
    }
}

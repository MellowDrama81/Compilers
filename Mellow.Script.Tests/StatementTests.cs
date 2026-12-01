using Mellow.Compilers;
using Mellow.Script.External;
using Mellow.Script.Values;
using System.Text;
using static Mellow.Script.Tests.ScriptRunner;

namespace Mellow.Script.Tests
{
    /// <summary>Statements: blocks, variables, if/else, loops, function declarations, keyword-like names and syntax errors.</summary>
    public class StatementTests
    {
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
            // declaring without a value
            ("{ var x; return x; }", "undefined"),
            ("{ var x; x = 3; return x; }", "3"),
            ("{ var x; var x; }", "ERROR x already declared"),
        };

        public static IEnumerable<object[]> Programs => Cases(programs);

        [Theory]
        [MemberData(nameof(Programs))]
        public void Runs(string source, string expected) => Assert.Equal(expected, Run(source));

        [Fact]
        public void ParsesLongPrograms()
        {
            // Whitespace ambiguity used to double the number of parse paths with every statement.
            string source = "{ var x = 0; " + string.Concat(Enumerable.Repeat("x = x + 1 * 2; ", 100)) + "return x; }";
            Assert.Equal("200", Run(source));
        }
    }
}

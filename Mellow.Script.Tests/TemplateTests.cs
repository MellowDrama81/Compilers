using static Mellow.Script.Tests.ScriptRunner;

namespace Mellow.Script.Tests
{
    /// <summary>Template literals: substitutions, multi-line text, escapes, <c>$</c> and braces, nesting, and syntax errors.</summary>
    public class TemplateTests
    {
        private static readonly (string Source, string Expected)[] expressions =
        {
            ("`plain`", "plain"),
            ("``", ""),
            ("`${1}`", "1"),
            ("`${1}${2}${3}`", "123"),
            ("`a ${1} b ${2} c ${3} d`", "a 1 b 2 c 3 d"),
            ("`1 + 2 = ${1 + 2}`", "1 + 2 = 3"),
            ("`${ 1 }`", "1"),
            // Spaces, comment markers and quotes inside the text are kept as they are.
            ("`  spaced   ${ 1 }   out  `", "  spaced   1   out  "),
            ("`// not a comment ${1} /* nor this */`", "// not a comment 1 /* nor this */"),
            ("`\"double\" and 'single'`", "\"double\" and 'single'"),
            ("`a\nb`", "a\nb"),
            // Values are converted to text as + converts them.
            ("`${null} ${undefined} ${true} ${2.5} ${NaN}`", "null undefined true 2.5 NaN"),
            ("`${[1, 2]} ${ {a: 1} }`", "[1, 2] {a: 1}"),
            ("`${\"text\"} ${'c'}`", "text c"),
            // A $ is text unless it's followed by {.
            ("`$5`", "$5"),
            ("`$`", "$"),
            ("`cost: $${10}`", "cost: $10"),
            ("`$$${1}$$`", "$$1$$"),
            ("`a $ b { c } d`", "a $ b { c } d"),
            ("`${1}}`", "1}"),
            // Escapes
            ("`\\``", "`"),
            ("`\\${1}`", "${1}"),
            ("`$\\{1}`", "${1}"),
            ("`\\\\${1}`", "\\1"),
            ("`tab\\there\\nnext \\u0041`", "tab\there\nnext A"),
            ("`a\\\nb`", "ab"),
            // Braces and backticks inside a substitution don't end it.
            ("`${ {a: {b: 1}}.a.b }`", "1"),
            ("`${ \"}\" }`", "}"),
            ("`${ function() { return \"}\"; }() }`", "}"),
            ("`outer ${ `inner ${1 + 1}` } end`", "outer inner 2 end"),
            ("`a ${true ? `yes` : `no`} b`", "a yes b"),
            ("`${ `${ `${1}` }` }`", "1"),
            // A template is a value like any other.
            ("`abc`.length", "3"),
            ("`ab`.toUpperCase()", "AB"),
            ("`${1}` + 1", "11"),
            ("`a` == \"a\"", "true"),
            ("[`a`, `b${1}`]", "[\"a\", \"b1\"]"),
        };

        private static readonly (string Source, string Expected)[] programs =
        {
            ("{ var name = \"Ann\"; return `Hello, ${name}!`; }", "Hello, Ann!"),
            ("{ var user = {name: \"Ann\", tags: [\"a\", \"b\"]}; return `${user.name} has ${user.tags.length} tags: ${user.tags.join(\", \")}`; }", "Ann has 2 tags: a, b"),
            ("{ var lines = `first\n  second\nthird`; return lines.split(\"\\n\"); }", "[\"first\", \"  second\", \"third\"]"),
            // Substitutions are evaluated in order, each time the template is.
            ("{ var calls = []; var f = function(x) { calls.push(x); return x; }; `${f(1)} ${f(2)} ${f(3)}`; return calls; }", "[1, 2, 3]"),
            ("{ var out = []; for (var i = 0; i < 3; i += 1) out.push(`#${i}`); return out; }", "[\"#0\", \"#1\", \"#2\"]"),
            ("{ var i = 0; return `${i += 1} ${i += 1} ${i}`; }", "1 2 2"),
            ("{ var f = function(n) { return `<${n}>`; }; return `${f(1)}${f(`x`)}`; }", "<1><x>"),
            ("{ var o = null; try { return `${o.name}`; } catch (e) { return e.message; } }", "Cannot read properties of null (reading 'name')"),
            // Line breaks become \n, whatever the source uses; an escaped \r stays.
            ("{ return `a\r\nb`; }", "a\nb"),
            ("{ return `a\rb`; }", "a\nb"),
            ("{ return `a\\r\\nb`.length; }", "4"),
            // A backslash before a line break continues the line, in strings too.
            ("{ return \"one \\\ntwo\"; }", "one two"),
            ("{ return \"one \\\r\ntwo\"; }", "one two"),
            // Syntax errors
            ("{ return `unterminated; }", "ERROR Not complete"),
            ("{ return `${1`; }", "ERROR Not complete"),
            ("{ return `${}`; }", "ERROR Not complete"),
            ("{ return `${1 2}`; }", "ERROR Not complete"),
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

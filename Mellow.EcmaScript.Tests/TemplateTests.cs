using static Mellow.EcmaScript.Tests.ScriptRunner;

namespace Mellow.EcmaScript.Tests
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
            ("`${[1, 2]} ${ {a: 1} }`", "1,2 [object Object]"),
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
            // Tagged templates call the tag with the text pieces, then the substitutions' values.
            ("{ var tag = function(s, a, b) { return [s, a, b]; }; return tag`x ${1} y ${2} z`; }", "[[\"x \", \" y \", \" z\"], 1, 2]"),
            ("{ var tag = function(s, a) { return [s, a]; }; return tag`${1}`; }", "[[\"\", \"\"], 1]"),
            ("{ var tag = function(s) { return [s, s.length]; }; return tag``; }", "[[\"\"], 1]"),
            ("{ var tag = function(s, a, b) { return s.length + \":\" + a + \",\" + b; }; return tag`${1}${2}`; }", "3:1,2"),
            ("{ var tag = function(s, a, b) { return b; }; return tag`${1}`; }", "undefined"),
            // The pieces' raw list keeps escapes as written; the pieces themselves resolve them.
            ("{ var tag = function(s) { return [s[0], s.raw[0], s[0].length, s.raw[0].length]; }; return tag`a\\tb`; }", "[\"a\tb\", \"a\\\\tb\", 3, 4]"),
            ("{ var tag = function(s) { return s.raw; }; return tag`\\${x} \\` ${1} \\u0041`; }", "[\"\\\\${x} \\\\` \", \" \\\\u0041\"]"),
            ("{ var tag = function(s) { return s.raw[0]; }; return tag`a\r\nb`; }", "a\nb"),
            ("{ var tag = function(s) { return JSON.stringify(s); }; return tag`a${1}b`; }", "[\"a\",\"b\"]"),
            // A tag can return anything.
            ("{ var tag = function(s, x) { return {text: s.join(\"?\"), value: x}; }; return tag`a${5}b`; }", "{text: \"a?b\", value: 5}"),
            ("{ var html = function(s, v) { return s[0] + String(v).replace(\"<\", \"&lt;\") + s[1]; }; return html`<p>${\"<b>\"}</p>`; }", "<p>&lt;b></p>"),
            // The tag is evaluated first, then the substitutions in order, then the call is made.
            ("{ var log = []; var tag = function() { log.push(\"call\"); }; var f = function(x) { log.push(x); return x; }; (function() { log.push(\"tag\"); return tag; })()`${f(1)}${f(2)}`; return log; }", "[\"tag\", 1, 2, \"call\"]"),
            // Calling a property passes the object as this, as for calls.
            ("{ var o = {v: 5, tag: function(s, x) { return this.v + x; }}; return [o.tag`${10}`, o[\"tag\"]`${20}`]; }", "[15, 25]"),
            // Tags chain, and the template can be on the next line.
            ("{ var tag = function(s) { return function(t) { return s[0] + t[0]; }; }; return tag`a``b`; }", "ab"),
            ("{ var tag = function(s) { return s[0]; }; return tag\n  `next line`; }", "next line"),
            ("{ var tag = function(s) { return s[0]; }; return tag`a`.length; }", "1"),
            // Each call gets new lists, so changing them doesn't affect the next call.
            ("{ var tag = function(s) { s.push(\"z\"); return s.length; }; var g = function() { return tag`a`; }; return [g(), g()]; }", "[2, 2]"),
            ("{ var o = null; return o?.tag`x`; }", "undefined"),
            ("{ var x = 3; return x`a`; }", "ERROR x is not a function, so it can't tag a template"),
            ("{ var o = {}; return o.missing`a`; }", "ERROR o.missing is not a function, so it can't tag a template"),
            // String.raw, and String
            ("{ return String.raw`a\\nb ${1 + 1} c`; }", "a\\nb 2 c"),
            ("{ return String.raw`C:\\temp\\new ${\"file\"}`; }", "C:\\temp\\new file"),
            ("{ return String.raw`\\${1}`; }", "\\${1}"),
            ("{ return String.raw`${1}${2}`; }", "12"),
            ("{ return String.raw``; }", ""),
            ("{ return String.raw({raw: [\"a\", \"b\", \"c\"]}, 1, 2, 3); }", "a1b2c"),
            ("{ return String.raw({raw: [\"a\", \"b\", \"c\"]}, 1); }", "a1bc"),
            ("{ return String.raw({raw: \"xyz\"}, 1, 2); }", "x1y2z"),
            ("{ return String.raw({raw: []}); }", ""),
            ("{ return String.raw(null); }", "ERROR String.raw expects a template, or an object with a raw list"),
            ("{ return String.raw({}); }", "ERROR String.raw expects a template, or an object with a raw list"),
            ("{ return [String(1), String(2.5), String(), String(null), String(undefined), String(true), String(\"s\"), String('c'), String([1, 2])]; }",
             "[\"1\", \"2.5\", \"\", \"null\", \"undefined\", \"true\", \"s\", \"c\", \"1,2\"]"),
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

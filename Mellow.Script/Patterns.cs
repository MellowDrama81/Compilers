using Mellow.Compilers.Patterns;

namespace Mellow.Script
{
    public class Patterns
    {
        public class Number : SequencePattern
        {
            public Number() : base(Digits.Optional(), '.', Digits) { }
        }
        public class Character : SequencePattern
        {
            public Character() : base('\'', Any(Not('\'', '\\'), Sequence('\\', Wildcard)), '\'') { }
        }

        public class String : SequencePattern
        {
            // A backslash always escapes the next character. (Allowing "any non-quote character, or \"" let a backslash
            // count as an ordinary character, so "a\"b" could also end at the escaped quote.)
            public String() : base('"', Any(Not('"', '\\'), Sequence('\\', Wildcard)).Repeat().Optional(), '"') { }
        }

        /// <summary>
        /// <c>// comment</c>, up to and including the end of the line. Including the newline matters: without it the
        /// comment could end early, and the rest of the line (<c>// return 5</c>) would be parsed as code.
        /// </summary>
        public class LineComment : SequencePattern
        {
            public LineComment() : base("//", Repeat(Not('\n')).Optional(), '\n') { }
        }

        /// <summary><c>/* comment */</c>, which may span lines. Ends at the first <c>*/</c>; comments don't nest.</summary>
        public class BlockComment : SequencePattern
        {
            // The classic /\*[^*]*\*+([^/*][^*]*\*+)*/ : any run of text that never contains "*/" until the end.
            public BlockComment() : base(
                "/*",
                Repeat(Not('*')).Optional(),
                Repeat('*'),
                Repeat(Sequence(Not('*', '/'), Repeat(Not('*')).Optional(), Repeat('*'))).Optional(),
                '/') { }
        }

        /// <summary>
        /// The pieces of a template literal, split at its substitutions as JavaScript's lexer does:
        /// <c>`a ${x} b ${y} c`</c> is a <see cref="TemplateHead"/> (<c>`a ${</c>), a <see cref="TemplateMiddle"/>
        /// (<c>} b ${</c>) and a <see cref="TemplateTail"/> (<c>} c`</c>), with the expressions between them, and
        /// <c>`abc`</c> is one <see cref="Template"/>. Each piece is a single token, so the spaces, newlines and
        /// <c>//</c> inside it are text rather than gaps. A <c>$</c> is text unless it's followed by <c>{</c>, so
        /// <c>`$5`</c> and <c>`$$${x}`</c> work as in JavaScript.
        /// </summary>
        public class Template : SequencePattern
        {
            public Template() : base('`', TemplateText(), '`') { }

            // Text, then any dollars that come just before the end (which can't be followed by anything else).
            internal static Pattern TemplateText()
            {
                Pattern escape = Sequence('\\', Wildcard);
                Pattern plain = Any(Not('`', '\\', '$'), escape);
                Pattern dollars = Repeat('$');
                return Sequence(
                    Any(plain, Sequence(dollars, Any(Not('{', '`', '\\', '$'), escape))).Repeat().Optional(),
                    dollars.Optional());
            }
        }

        /// <summary>The start of a template literal with substitutions: <c>`text${</c>. See <see cref="Template"/>.</summary>
        public class TemplateHead : SequencePattern
        {
            public TemplateHead() : base('`', Template.TemplateText(), "${") { }
        }

        /// <summary>The text between two substitutions: <c>}text${</c>. See <see cref="Template"/>.</summary>
        public class TemplateMiddle : SequencePattern
        {
            public TemplateMiddle() : base('}', Template.TemplateText(), "${") { }
        }

        /// <summary>The end of a template literal with substitutions: <c>}text`</c>. See <see cref="Template"/>.</summary>
        public class TemplateTail : SequencePattern
        {
            public TemplateTail() : base('}', Template.TemplateText(), '`') { }
        }

        /// <summary>Whitespace and comments: what's skipped between tokens.</summary>
        public class Gap : Pattern
        {
            public Gap() : base(Repeat(Any(WhitespaceCharacter, new LineComment(), new BlockComment()))) { }
        }

        /// <summary>
        /// A regular expression literal: <c>/pattern/flags</c>. The pattern may contain escapes (<c>\/</c>) and character
        /// classes, in which <c>/</c> needn't be escaped (<c>[/]</c>). It can't be empty or start with <c>*</c>, so it never
        /// clashes with <c>//</c> or <c>/* */</c> comments.
        /// </summary>
        /// <remarks>
        /// Unlike JavaScript, no special lexer rule is needed to tell this apart from division: the grammar never puts
        /// two expressions side by side, so a regex can only appear where an operand is expected, and division only
        /// where an operator is.
        /// </remarks>
        public class RegularExpression : SequencePattern
        {
            public RegularExpression() : base(
                '/',
                Any(Not('/', '\\', '[', '\n', '*'), Escape(), Class()),
                Any(Not('/', '\\', '[', '\n'), Escape(), Class()).Repeat().Optional(),
                '/',
                Letters.Optional()) { }

            private static Pattern Escape() => Sequence('\\', Not('\n'));

            private static Pattern Class() => Sequence('[', Any(Not(']', '\\', '\n'), Escape()).Repeat().Optional(), ']');
        }

        /// <summary>
        /// Words that can't be names. The grammar matches them with <c>[Keyword]</c>, so they're only recognised as
        /// whole words: <c>variable</c> and <c>returnValue</c> are names, not <c>var iable</c> or <c>return Value</c>.
        /// </summary>
        public static readonly string[] Keywords =
        {
            "var", "let", "const", "function", "return", "if", "else", "while", "do", "for", "break", "continue",
            "try", "catch", "finally", "throw", "switch", "case", "default",
            "true", "false", "null", "undefined",
            "typeof", "void", "delete", "in", "instanceof", "new", "class", "extends", "super", "yield", "await",
        };

        private static Pattern Word() => Pattern.Sequence(Pattern.Any('_', Pattern.Letter), Pattern.Repeat(Pattern.Any('_', Pattern.Letter, Pattern.Digit)).Optional());

        /// <summary>A name: a word that isn't one of the <see cref="Keywords"/>.</summary>
        public class Identifier : Pattern
        {
            public Identifier() : base(Word().Except(Any(Keywords.Select(Literal)))) { }
        }

        /// <summary>
        /// A property name after <c>.</c> or before <c>:</c> in an object literal or pattern, where any word will do,
        /// keywords included, as in JavaScript: <c>map.delete(key)</c>, <c>{default: 1}</c>.
        /// </summary>
        public class IdentifierName : Pattern
        {
            public IdentifierName() : base(Word()) { }
        }
    }
}

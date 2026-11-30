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
        /// Whitespace and comments: what's skipped between tokens, and what must separate a keyword from a following
        /// name (<c>return x</c>, <c>return/* why */x</c>).
        /// </summary>
        public class Gap : Pattern
        {
            public Gap() : base(Repeat(Any(WhitespaceCharacter, new LineComment(), new BlockComment()))) { }
        }

        public static readonly string[] Keywords =
        {
            "var", "function", "return", "if", "else", "while", "do", "for", "break", "continue",
            "try", "catch", "finally", "throw", "switch", "case", "default",
            "true", "false", "null", "undefined",
        };

        public class Identifier : Pattern
        {
            public Identifier() : base(
                Sequence(Any('_', Letter), Repeat(Any('_', Letter, Digit)).Optional())
                    .Except(Any(Keywords.Select(Literal)))) { }
        }
    }
}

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
            public String() : base('"', Any(Not('"'), "\\\"").Repeat().Optional(), '"') { }
        }

        public static readonly string[] Keywords =
        {
            "var", "function", "return", "if", "else", "while", "for", "break", "continue",
            "try", "catch", "finally", "throw",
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

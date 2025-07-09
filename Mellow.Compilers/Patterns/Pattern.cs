using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public abstract class Pattern
    {
        public abstract IReader CreateReader();

        public RepeatPattern Repeat() => new RepeatPattern(this);
        public OptionalPattern Optional() => new OptionalPattern(this);

        public static WildcardPattern Wildcard { get; } = WildcardPattern.Instance;
        public static DigitPattern Digit { get; } = DigitPattern.Instance;
        public static LetterPattern Letter { get; } = LetterPattern.Instance;
        public static CharacterPattern Character(char value) => new CharacterPattern(value);
        public static SequencePattern Literal(string value) => new SequencePattern(value.Select(Character));
        public static SequencePattern Sequence(IEnumerable<Pattern> patterns) => new SequencePattern(patterns);
        public static SequencePattern Sequence(params Pattern[] patterns) => new SequencePattern(patterns);
        public static AnyPattern Any(IEnumerable<Pattern> patterns) => new AnyPattern(patterns);
        public static AnyPattern Any(params Pattern[] patterns) => new AnyPattern(patterns);
        public static AnyPattern Any(IEnumerable<char> values) => new AnyPattern(values.Select(Character));
        public static NotCharacterPattern Not(IEnumerable<char> values) => new NotCharacterPattern(values);
        public static NotCharacterPattern Not(params char[] values) => new NotCharacterPattern(values);
        public static RepeatPattern Repeat(Pattern pattern) => new RepeatPattern(pattern);
        public static OptionalPattern Optional(Pattern pattern) => new OptionalPattern(pattern);

        public static implicit operator Pattern(char value) => Character(value);
        public static implicit operator Pattern(string sequence) => Sequence(sequence);
    }
}

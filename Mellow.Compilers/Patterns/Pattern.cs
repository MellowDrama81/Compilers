using Mellow.Compilers.Matchers;
using Mellow.Compilers.Rules;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public abstract class Pattern : IPattern
    {
        protected Pattern(Pattern pattern) 
        {
            Matcher = pattern.Matcher;
        }

        protected Pattern(IMatcher matcher)
        {
            Matcher = matcher;
        }

        public IMatcher Matcher { get; }

        public static Pattern Literal(string sequence) => Sequence(sequence.Select(Character));
        public static Pattern Sequence(IEnumerable<Pattern> patterns) => new SequencePattern(patterns);
        public static Pattern Sequence(params Pattern[] patterns) => new SequencePattern(patterns);
        public static Pattern Any(IEnumerable<Pattern> patterns) => new AnyPattern(patterns);
        public static Pattern Any(params Pattern[] patterns) => new AnyPattern(patterns);
        public static Pattern Repeat(Pattern pattern) => new RepeatPattern(pattern);
        public static Pattern Optional(Pattern pattern) => new OptionalPattern(pattern);
        public static Pattern Character(char value) => new CharacterPattern(value);
        public static Pattern Character(Rule rule) => new CharacterPattern(rule);

        public static Pattern Letter { get; } = Character(Rule.Letter);
        public static Pattern Digit { get; } = Character(Rule.Digit);
        public static Pattern LetterOrDigit { get; } = Character(Rule.LetterOrDigit);
        public static Pattern WhitespaceCharacter { get; } = Character(Rule.Whitespace);
        public static Pattern Wildcard { get; } = Character(Rule.Wildcard);


        public static Pattern Letters { get; } = Letter.Repeat();
        public static Pattern Digits { get; } = Digit.Repeat();
        public static Pattern LettersOrDigits { get; } = LetterOrDigit.Repeat();
        public static Pattern Whitespace { get; } = WhitespaceCharacter.Repeat();
        public static Pattern Wildcards { get; } = Wildcard.Repeat();

        public static Rule Not(Rule rule) => Rule.Not(rule);
        public static Rule Not(IEnumerable<Rule> rules) => Rule.Not(Rule.Any(rules));
        public static Rule Not(params Rule[] rules) => Rule.Not(Rule.Any(rules));

        public static Pattern Except(Pattern pattern, Pattern excluded) => new ExceptPattern(pattern, excluded);

        public Pattern Repeat() => Repeat(this);
        public Pattern Except(Pattern excluded) => Except(this, excluded);
        public Pattern Optional() => Optional(this);
        public Pattern Then(Pattern pattern) => Sequence(this, pattern);
        public Pattern Or(Pattern pattern) => Any(this, pattern);

        public static implicit operator Pattern(char value) => Character(value);
        public static implicit operator Pattern(Rule rule) => Character(rule);
        public static implicit operator Pattern(string sequence) => Literal(sequence);
        public static implicit operator Pattern(Pattern[] values) => Any(values);

        public static Pattern Create(Type type)
        {
            ConstructorInfo? constructor = type.GetConstructor(Type.EmptyTypes);
            if (constructor is null) throw new ArgumentException("Invalid pattern type");
            object instance = constructor.Invoke(Array.Empty<object>());
            Pattern? pattern = instance as Pattern;
            if (pattern is null) throw new ArgumentException("Invalid pattern type");
            return pattern;
        }

        public static IMatcher GetMatcher(Type patternType) => Create(patternType).Matcher;
    }
}

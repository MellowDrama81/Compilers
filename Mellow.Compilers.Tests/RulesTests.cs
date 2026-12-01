using Mellow.Compilers.Rules;

namespace Mellow.Compilers.Tests
{
    public class RulesTests
    {
        [Theory]
        [InlineData('a', true)]
        [InlineData('b', false)]
        [InlineData('A', false)]
        public void CharacterMatchesExactly(char value, bool expected) => Assert.Equal(expected, Rule.Character('a').Matches(value));

        [Theory]
        [InlineData('a', true)]
        [InlineData('Z', true)]
        [InlineData('é', true)]
        [InlineData('1', false)]
        [InlineData('_', false)]
        [InlineData(' ', false)]
        public void LetterMatchesLetters(char value, bool expected) => Assert.Equal(expected, Rule.Letter.Matches(value));

        [Theory]
        [InlineData('0', true)]
        [InlineData('9', true)]
        [InlineData('٣', true)]   // Unicode digits count, as char.IsDigit says.
        [InlineData('a', false)]
        public void DigitMatchesDigits(char value, bool expected) => Assert.Equal(expected, Rule.Digit.Matches(value));

        [Theory]
        [InlineData('a', true)]
        [InlineData('1', true)]
        [InlineData('_', false)]
        public void LetterOrDigitMatchesBoth(char value, bool expected) => Assert.Equal(expected, Rule.LetterOrDigit.Matches(value));

        [Theory]
        [InlineData(' ', true)]
        [InlineData('\t', true)]
        [InlineData('\n', true)]
        [InlineData('a', false)]
        public void WhitespaceMatchesWhitespace(char value, bool expected) => Assert.Equal(expected, Rule.Whitespace.Matches(value));

        [Theory]
        [InlineData('a')]
        [InlineData('\0')]
        [InlineData('\n')]
        public void WildcardMatchesAnything(char value) => Assert.True(Rule.Wildcard.Matches(value));

        [Fact]
        public void NotAndAnyCombine()
        {
            Rule notDigit = Rule.Not(Rule.Digit);
            Assert.True(notDigit.Matches('a'));
            Assert.False(notDigit.Matches('1'));

            Rule aOrB = Rule.Any('a', 'b');
            Assert.True(aOrB.Matches('a'));
            Assert.True(aOrB.Matches('b'));
            Assert.False(aOrB.Matches('c'));
        }

        [Fact]
        public void CharConvertsToRule()
        {
            Rule rule = 'x';
            Assert.True(rule.Matches('x'));
            Assert.Equal(Rule.Character('x'), rule);
        }

        // Rules are compared and hashed by structure, because the parser uses them (and the matchers and token parsers
        // built from them) as dictionary keys.
        [Fact]
        public void EqualRulesAreEqualAndHashAlike()
        {
            AssertEqualAndHashAlike(Rule.Character('a'), Rule.Character('a'));
            AssertEqualAndHashAlike(Rule.Any('a', 'b'), Rule.Any('b', 'a'));
            AssertEqualAndHashAlike(Rule.Not(Rule.Digit), Rule.Not(Rule.Digit));
            AssertEqualAndHashAlike(Rule.Letter, Rule.Letter);

            Assert.NotEqual(Rule.Character('a'), Rule.Character('b'));
            Assert.NotEqual<Rule>(Rule.Letter, Rule.Digit);
            Assert.NotEqual<Rule>(Rule.Any('a', 'b'), Rule.Any('a', 'c'));
            Assert.NotEqual<Rule>(Rule.Not(Rule.Digit), Rule.Digit);
        }

        private static void AssertEqualAndHashAlike(Rule left, Rule right)
        {
            Assert.True(left.Equals(right));
            Assert.Equal(left.GetHashCode(), right.GetHashCode());
        }
    }
}

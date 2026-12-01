using Mellow.Compilers.Patterns;
using Mellow.Compilers.Rules;

namespace Mellow.Compilers.Tests
{
    public class NoDefaultConstructorPattern : Pattern
    {
        public NoDefaultConstructorPattern(string text) : base(Literal(text)) { }
    }

    public class PatternsTests
    {
        private static bool Matches(Pattern pattern, string text)
        {
            var matcher = pattern.Matcher;
            foreach (char character in text) matcher = matcher.Write(character);
            return matcher.Complete;
        }

        private static bool Matches<TPattern>(string text) where TPattern : Pattern, new() => Matches(new TPattern(), text);

        [Theory]
        [InlineData("0", true)]
        [InlineData("123", true)]
        [InlineData("", false)]
        [InlineData("1.5", false)]
        [InlineData("-1", false)]
        [InlineData("a", false)]
        public void IntegerPattern(string text, bool expected) => Assert.Equal(expected, Matches<IntegerPattern>(text));

        [Theory]
        [InlineData("1.5", true)]
        [InlineData(".5", true)]
        [InlineData("1", false)]
        [InlineData("1.", false)]
        [InlineData(".", false)]
        public void DecimalPattern(string text, bool expected) => Assert.Equal(expected, Matches<DecimalPattern>(text));

        [Theory]
        [InlineData("1", true)]
        [InlineData("1.5", true)]
        [InlineData(".5", true)]
        [InlineData("1.", false)]
        [InlineData("", false)]
        public void NumberPattern(string text, bool expected) => Assert.Equal(expected, Matches<NumberPattern>(text));

        [Theory]
        [InlineData(" ", true)]
        [InlineData("\t\n ", true)]
        [InlineData("", false)]
        [InlineData(" a", false)]
        public void WhitespacePattern(string text, bool expected) => Assert.Equal(expected, Matches<WhitespacePattern>(text));

        [Fact]
        public void BuildingBlocks()
        {
            Assert.True(Matches(Pattern.Literal("abc"), "abc"));
            Assert.True(Matches(Pattern.Sequence('a', 'b'), "ab"));
            Assert.True(Matches(Pattern.Character('a').Then('b'), "ab"));
            Assert.True(Matches(Pattern.Character('a').Or('b'), "b"));
            Assert.True(Matches(Pattern.Any("x", "yz"), "yz"));
            Assert.True(Matches(Pattern.Letters, "abc"));
            Assert.False(Matches(Pattern.Letters, "ab1"));
            Assert.True(Matches(Pattern.Digits, "42"));
            Assert.True(Matches(Pattern.LettersOrDigits, "a1b2"));
            Assert.True(Matches(Pattern.Wildcards, "a 1!"));
            Assert.True(Matches(Pattern.Character(Pattern.Not('x', 'y')), "z"));
            Assert.False(Matches(Pattern.Character(Pattern.Not('x', 'y')), "x"));
        }

        [Fact]
        public void ImplicitConversions()
        {
            Pattern fromChar = 'a';
            Pattern fromString = "ab";
            Pattern fromRule = Rule.Digit;
            Pattern fromArray = new Pattern[] { "x", "y" };

            Assert.True(Matches(fromChar, "a"));
            Assert.True(Matches(fromString, "ab"));
            Assert.True(Matches(fromRule, "7"));
            Assert.True(Matches(fromArray, "y"));
        }

        [Fact]
        public void CreateNeedsAPatternWithAParameterlessConstructor()
        {
            Assert.IsType<IntegerPattern>(Pattern.Create(typeof(IntegerPattern)));
            Assert.Throws<ArgumentException>(() => Pattern.Create(typeof(string)));
            Assert.Throws<ArgumentException>(() => Pattern.Create(typeof(NoDefaultConstructorPattern)));
        }
    }
}

using Mellow.Compilers.Matchers;
using Mellow.Compilers.Patterns;

namespace Mellow.Compilers.Tests
{
    public class MatchersTests
    {
        private static IMatcher Run(IMatcher matcher, string text)
        {
            foreach (char character in text) matcher = matcher.Write(character);
            return matcher;
        }

        private static IMatcher Of(Pattern pattern) => pattern.Matcher;

        [Fact]
        public void LiteralMatchesCharacterByCharacter()
        {
            IMatcher literal = Of(Pattern.Literal("ab"));

            IMatcher partial = Run(literal, "a");
            Assert.True(partial.Valid);
            Assert.False(partial.Complete);

            Assert.True(Run(literal, "ab").Complete);
            Assert.False(Run(literal, "abc").Valid);
            Assert.False(Run(literal, "ac").Valid);
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("a", true)]
        [InlineData("b", false)]
        [InlineData("aa", false)]
        public void OptionalMatchesZeroOrOne(string text, bool complete) =>
            Assert.Equal(complete, Run(Of(Pattern.Literal("a").Optional()), text).Complete);

        [Theory]
        [InlineData("", false)]
        [InlineData("a", true)]
        [InlineData("aaa", true)]
        [InlineData("ab", false)]
        public void RepeatMatchesOneOrMore(string text, bool complete) =>
            Assert.Equal(complete, Run(Of(Pattern.Character('a').Repeat()), text).Complete);

        [Theory]
        [InlineData("", true)]
        [InlineData("aaa", true)]
        public void RepeatOptionalMatchesZeroOrMore(string text, bool complete) =>
            Assert.Equal(complete, Run(Of(Pattern.Character('a').Repeat().Optional()), text).Complete);

        [Theory]
        [InlineData("b", true)]
        [InlineData("ab", true)]
        [InlineData("a", false)]
        [InlineData("aab", false)]
        public void SequenceWithOptionalHead(string text, bool complete) =>
            Assert.Equal(complete, Run(Of(Pattern.Sequence(Pattern.Character('a').Optional(), 'b')), text).Complete);

        [Fact]
        public void AnyTracksEveryAlternative()
        {
            IMatcher any = Of(Pattern.Any("ab", "ac"));
            Assert.True(Run(any, "a").Valid);
            Assert.True(Run(any, "ab").Complete);
            Assert.True(Run(any, "ac").Complete);
            Assert.False(Run(any, "ad").Valid);
        }

        [Theory]
        [InlineData("if", false)]       // excluded
        [InlineData("i", true)]
        [InlineData("iff", true)]       // only exact matches are excluded
        [InlineData("", false)]
        public void ExceptExcludesExactMatches(string text, bool complete) =>
            Assert.Equal(complete, Run(Of(Pattern.Letters.Except("if")), text).Complete);

        [Theory]
        [InlineData("ab", true)]
        [InlineData("abc", false)]
        [InlineData("abcd", true)]
        public void ExceptWorksPastAPrefixOfTheExcludedText(string text, bool complete) =>
            Assert.Equal(complete, Run(Of(Pattern.Letters.Except("abc")), text).Complete);

        [Fact]
        public void ExceptThatExcludesTheEmptyMatchStillMatchesTheRest()
        {
            IMatcher letters = Of(Pattern.Letters.Optional().Except(Pattern.Literal("x").Optional()));
            Assert.False(letters.Complete);              // "" is excluded
            Assert.True(Run(letters, "ab").Complete);
            Assert.False(Run(letters, "x").Complete);
        }

        [Fact]
        public void FactoriesNormalise()
        {
            IMatcher a = Of(Pattern.Character('a'));

            // Wrapping twice is the same as once.
            Assert.Equal(OptionalMatcher.Create(a), OptionalMatcher.Create(OptionalMatcher.Create(a)));
            Assert.Equal(RepeatMatcher.Create(a), RepeatMatcher.Create(RepeatMatcher.Create(a)));

            // A single alternative is just that matcher, and duplicates collapse.
            Assert.Same(a, AnyMatcher.Create(a));
            Assert.Same(a, AnyMatcher.Create(a, a));

            // An empty head is skipped, and an invalid part makes the whole sequence invalid.
            Assert.Same(a, SequenceMatcher.Create(CompleteMatcher.Instance, a));
            Assert.Same(InvalidMatcher.Instance, SequenceMatcher.Create(a, InvalidMatcher.Instance));
            Assert.Same(InvalidMatcher.Instance, ExceptMatcher.Create(InvalidMatcher.Instance, a));
            Assert.Same(a, ExceptMatcher.Create(a, InvalidMatcher.Instance));
        }

        // The parser caches token parsers by matcher, so matchers built separately for the same text must be equal.
        [Fact]
        public void EqualMatchersAreEqualAndHashAlike()
        {
            AssertEqualAndHashAlike(Of(Pattern.Literal("ab")), Of(Pattern.Literal("ab")));
            AssertEqualAndHashAlike(Of(Pattern.Any("x", "y")), Of(Pattern.Any("y", "x")));
            AssertEqualAndHashAlike(Run(Of(Pattern.Literal("abc")), "a"), Run(Of(Pattern.Literal("abc")), "a"));
            AssertEqualAndHashAlike(Of(Pattern.Letters.Except("if")), Of(Pattern.Letters.Except("if")));

            Assert.NotEqual(Of(Pattern.Literal("ab")), Of(Pattern.Literal("ac")));
            Assert.Single(new HashSet<IMatcher> { Of(Pattern.Literal("ab")), Of(Pattern.Literal("ab")) });
        }

        [Fact]
        public void MatcherSourceCachesMatchers()
        {
            MatcherSource source = new MatcherSource();
            Assert.Same(source.Get("ab"), source.Get("ab"));
            Assert.Same(source.Get(typeof(IntegerPattern)), source.Get(typeof(IntegerPattern)));
            Assert.Same(source.GetIgnore(new TypeSet(new[] { typeof(WhitespacePattern) })), source.GetIgnore(new TypeSet(new[] { typeof(WhitespacePattern) })));
        }

        private static void AssertEqualAndHashAlike(IMatcher left, IMatcher right)
        {
            Assert.True(left.Equals(right));
            Assert.Equal(left.GetHashCode(), right.GetHashCode());
        }
    }
}

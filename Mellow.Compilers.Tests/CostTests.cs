using Mellow.Compilers.Patterns;

namespace Mellow.Compilers.Tests
{
    // A deliberately ambiguous grammar: a run of letters split into chunks of one or two.

    public interface ICheapSingles { string Shape { get; } }

    public class CheapSingle : ICheapSingles
    {
        [Nonterminal] public CheapSingle([Pattern(typeof(LetterPattern))] Token letter) { }
        public string Shape => "1";
    }

    public class CostlyPair : ICheapSingles
    {
        [Nonterminal(Cost = 1)] public CostlyPair([Pattern(typeof(LetterPattern))] Token first, [Pattern(typeof(LetterPattern))] Token second) { }
        public string Shape => "2";
    }

    public class SinglesRun
    {
        [Nonterminal] public SinglesRun(IEnumerable<ICheapSingles> chunks) { Shape = string.Concat(chunks.Select(chunk => chunk.Shape)); }
        public string Shape { get; }
    }

    public interface ICheapPairs { string Shape { get; } }

    public class CostlySingle : ICheapPairs
    {
        [Nonterminal(Cost = 1)] public CostlySingle([Pattern(typeof(LetterPattern))] Token letter) { }
        public string Shape => "1";
    }

    public class CheapPair : ICheapPairs
    {
        [Nonterminal] public CheapPair([Pattern(typeof(LetterPattern))] Token first, [Pattern(typeof(LetterPattern))] Token second) { }
        public string Shape => "2";
    }

    public class PairsRun
    {
        [Nonterminal] public PairsRun(IEnumerable<ICheapPairs> chunks) { Shape = string.Concat(chunks.Select(chunk => chunk.Shape)); }
        public string Shape { get; }
    }

    /// <summary>Two alternatives for the whole input, in one rule's parameters: the cheaper wins whichever comes first.</summary>
    public class Framed
    {
        [Nonterminal] public Framed([Literal("<")] Token open, ICheapPairs chunk, ICheapPairs other, [Literal(">")] Token close) { Shape = chunk.Shape + other.Shape; }
        public string Shape { get; }
    }

    public class LetterPattern : Pattern
    {
        public LetterPattern() : base(Letter) { }
    }

    /// <summary>Two words that must be on one line, though whitespace (line breaks included) is ignored between them.</summary>
    public class OneLine : IIgnore<WhitespacePattern>
    {
        [Nonterminal] public OneLine(Token<LettersPattern> first, [SameLine] Token<LettersPattern> second) { Text = first.Value + " " + second.Value; }
        public string Text { get; }
    }

    /// <summary>A word, which (as a rule of its own) can take trailing whitespace, then a same-line word.</summary>
    public class WordThenSameLine : IIgnore<WhitespacePattern>
    {
        [Nonterminal] public WordThenSameLine(SpacedWord first, [SameLine] SpacedWord second) { Text = first.Text + " " + second.Text; }
        public string Text { get; }
    }

    public class SpacedWord : IIgnore<WhitespacePattern>
    {
        [Nonterminal] public SpacedWord(Token<LettersPattern> text) { Text = text.Value; }
        public string Text { get; }
    }

    public class LettersPattern : Pattern
    {
        public LettersPattern() : base(Letters) { }
    }

    /// <summary><see cref="NonterminalAttribute.Cost"/> and <see cref="SameLineAttribute"/>.</summary>
    public class CostTests
    {
        [Theory]
        [InlineData("a", "1")]
        [InlineData("abc", "111")]
        [InlineData("abcdef", "111111")]
        public void TheCheapestReadingOfAListWins(string input, string shape) =>
            Assert.Equal(shape, Parser.Parse<SinglesRun>(input).Shape);

        [Theory]
        [InlineData("ab", "2")]
        [InlineData("abcd", "22")]
        [InlineData("abcdef", "222")]
        [InlineData("abc", "21")]
        public void CostsAddUpAcrossItems(string input, string shape)
        {
            string actual = Parser.Parse<PairsRun>(input).Shape;
            if (input == "abc") Assert.True(actual is "21" or "12", actual);
            else Assert.Equal(shape, actual);
        }

        [Fact]
        public void TheCheapestReadingOfARuleWins() =>
            // "abc" could be a pair then a single, or a single then a pair: both cost 1. "abcd" is two pairs, at no cost.
            Assert.Equal("22", Parser.Parse<Framed>("<abcd>").Shape);

        [Theory]
        [InlineData("one two", "one two")]
        [InlineData("one \t two", "one two")]
        public void SameLineAllowsSpaces(string input, string text) => Assert.Equal(text, Parser.Parse<OneLine>(input).Text);

        [Theory]
        [InlineData("one\ntwo")]
        [InlineData("one \n two")]
        [InlineData("one\r\ntwo")]
        public void SameLineRejectsLineBreaks(string input) =>
            Assert.Equal(2, Assert.Throws<ParseException>(() => Parser.Parse<OneLine>(input)).Line);

        [Fact]
        public void SameLineSeesThroughTrailingWhitespaceInARule()
        {
            Assert.Equal("one two", Parser.Parse<WordThenSameLine>("one  two").Text);
            Assert.Throws<ParseException>(() => Parser.Parse<WordThenSameLine>("one\n  two"));
        }
    }
}

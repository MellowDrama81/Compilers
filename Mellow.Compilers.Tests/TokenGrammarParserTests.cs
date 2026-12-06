namespace Mellow.Compilers.Tests;

public class TokenGrammarParserTests
{
    /// <summary>Reads one character per token. The terminal "gap" matches anywhere without reading anything.</summary>
    private sealed class Characters(string input) : ITokenSource
    {
        public bool TryRead(int offset, int grammarContext, TerminalAttribute terminal, out TerminalMatch match)
        {
            if (terminal.Name == "gap")
            {
                match = new TerminalMatch("", offset);
                return true;
            }
            match = new TerminalMatch(terminal.Name, offset + 1);
            return offset < input.Length && input[offset].ToString() == terminal.Name;
        }

        public bool IsEnd(int offset) => offset == input.Length;
    }

    public abstract class Sign;

    public sealed class NoSign : Sign
    {
        [Nonterminal]
        public NoSign() { }
    }

    public sealed class Minus : Sign
    {
        [Nonterminal]
        public Minus([Terminal("-")] string minus) { }
    }

    public sealed class Term
    {
        [Nonterminal]
        public Term(Sign sign, [Terminal("x")] string x) => Negative = sign is Minus;

        public bool Negative { get; }
    }

    public abstract class Terms
    {
        public abstract int Count { get; }
        public abstract int Negatives { get; }
    }

    public sealed class OneTerm : Terms
    {
        private readonly Term term;

        [Nonterminal]
        public OneTerm(Term term) => this.term = term;

        public override int Count => 1;
        public override int Negatives => term.Negative ? 1 : 0;
    }

    public sealed class MoreTerms : Terms
    {
        [Nonterminal]
        public MoreTerms(Terms rest, [Terminal("gap")] string gap, Term term)
        {
            Count = rest.Count + 1;
            Negatives = rest.Negatives + (term.Negative ? 1 : 0);
        }

        public override int Count { get; }
        public override int Negatives { get; }
    }

    [Theory]
    [InlineData("x", 1, 0)]
    [InlineData("-x", 1, 1)]
    [InlineData("x-xx-x", 4, 2)]
    public void ItemsStartingWithANullableSymbolOrAZeroWidthTerminalStillParse(string input, int count, int negatives)
    {
        Terms terms = TokenGrammarParser.Parse<Terms>(new Characters(input));

        Assert.Equal(count, terms.Count);
        Assert.Equal(negatives, terms.Negatives);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("x-", 2)]
    [InlineData("x--x", 2)]
    public void ParseErrorsReportTheFurthestOffsetReached(string input, int offset)
    {
        var error = Assert.Throws<TokenParseException>(() => TokenGrammarParser.Parse<Terms>(new Characters(input)));

        Assert.Equal(offset, error.Offset);
    }

    [Fact]
    public void LongLeftRecursiveListsParse()
    {
        Terms terms = TokenGrammarParser.Parse<Terms>(new Characters(string.Concat(Enumerable.Repeat("x-x", 20_000))));

        Assert.Equal(40_000, terms.Count);
        Assert.Equal(20_000, terms.Negatives);
    }
}

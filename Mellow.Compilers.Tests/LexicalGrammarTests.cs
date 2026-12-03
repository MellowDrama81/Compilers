namespace Mellow.Compilers.Tests;

public class LexicalGrammarTests
{
    [Fact]
    public void FixedDigitReadsCanPreserveOrAdvanceTheCursorOnFailure()
    {
        int offset = 1;
        Assert.False(LexicalReader.TryReadFixedDigits(" 1z", ref offset, 16, 2, out _));
        Assert.Equal(1, offset);
        Assert.False(LexicalReader.TryReadFixedDigits(" 1z", ref offset, 16, 2, out _, consumeOnFailure: true));
        Assert.Equal(2, offset);
    }

    public readonly record struct Symbol(string Value, int End, bool AfterLineBreak = false);

    public sealed class Production
    {
        [Nonterminal]
        public Production([Terminal("@@", 1)] Symbol symbol) => Symbol = symbol;

        public Symbol Symbol { get; }
    }

    [Fact]
    public void ConstructorGrammarSelectsTheLexicalGoalAndReusesScannedTokens()
    {
        const string input = "/* comment\n */ @@";
        var tokenizer = new Tokenizer<LexicalReader, Symbol>(
            [
                new((reader, goal) => goal == 1 && reader.Matches("@@"),
                    reader => new Symbol(reader.ReadLiteral(["@", "@@"])!, reader.Offset)),
                new((reader, _) => reader.Matches("@"),
                    reader => new Symbol(reader.ReadLiteral(["@"])!, reader.Offset)),
            ],
            ch => ch == ' ', ch => ch == '\n', [new CommentRule("/*", "*/")],
            reader => new Symbol("", reader.Offset),
            symbol => symbol with { AfterLineBreak = true },
            (_, message, position) => new FormatException($"{message} at {position}"));
        Dictionary<(int Offset, int Goal), int> reads = new();

        Symbol Scan(int offset, int goal)
        {
            reads[(offset, goal)] = reads.GetValueOrDefault((offset, goal)) + 1;
            return tokenizer.Read(new LexicalReader(input, offset), goal);
        }

        static bool Match(LexicalTokenSource<Symbol, FormatException> source, Symbol symbol, int offset,
            int context, TerminalAttribute terminal, out TerminalMatch match)
        {
            match = new TerminalMatch(symbol, symbol.End);
            return symbol.Value == terminal.Name;
        }

        var tokens = new LexicalTokenSource<Symbol, FormatException>(Scan, symbol => symbol.Value.Length == 0, Match);
        Assert.Equal("@", tokens.Read(0)?.Value);
        Assert.Equal("@@", tokens.Read(0, 1)?.Value);

        Production production = TokenGrammarParser.Parse<Production>(tokens);

        Assert.Equal(new Symbol("@@", input.Length, AfterLineBreak: true), production.Symbol);
        Assert.Equal(1, reads[(0, 0)]);
        Assert.Equal(1, reads[(0, 1)]);
    }
}

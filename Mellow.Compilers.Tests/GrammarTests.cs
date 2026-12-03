using Mellow.Compilers.Patterns;

namespace Mellow.Compilers.Tests
{
    // A small calculator grammar, used to test the parser engine without Mellow.EcmaScript.
    [Ignore(typeof(WhitespacePattern))]
    public interface ICalcExpression { long Evaluate(); }
    public interface ICalcTerm : ICalcExpression { }
    public interface ICalcFactor : ICalcTerm { }

    public class CalcAdd : ICalcExpression
    {
        [Nonterminal]
        public CalcAdd(ICalcExpression left, [Literal("+")] Token op, ICalcTerm right) { Left = left; Right = right; }
        public ICalcExpression Left { get; }
        public ICalcTerm Right { get; }
        public long Evaluate() => Left.Evaluate() + Right.Evaluate();
    }

    public class CalcSubtract : ICalcExpression
    {
        [Nonterminal]
        public CalcSubtract(ICalcExpression left, [Literal("-")] Token op, ICalcTerm right) { Left = left; Right = right; }
        public ICalcExpression Left { get; }
        public ICalcTerm Right { get; }
        public long Evaluate() => Left.Evaluate() - Right.Evaluate();
    }

    public class CalcMultiply : ICalcTerm
    {
        [Nonterminal]
        public CalcMultiply(ICalcTerm left, [Literal("*")] Token op, ICalcFactor right) { Left = left; Right = right; }
        public ICalcTerm Left { get; }
        public ICalcFactor Right { get; }
        public long Evaluate() => Left.Evaluate() * Right.Evaluate();
    }

    public class CalcNumber : ICalcFactor
    {
        [Nonterminal]
        public CalcNumber(Token<IntegerPattern> digits) { Value = long.Parse(digits.Value); }
        public long Value { get; }
        public long Evaluate() => Value;
    }

    public class CalcParentheses : ICalcFactor
    {
        [Nonterminal]
        public CalcParentheses([Literal("(")] Token open, ICalcExpression inner, [Literal(")")] Token close) { Inner = inner; }
        public ICalcExpression Inner { get; }
        public long Evaluate() => Inner.Evaluate();
    }

    public class NumberList : IIgnore<WhitespacePattern>
    {
        [Nonterminal]
        public NumberList([Literal("[")] Token open, [Separator(",")] IEnumerable<CalcNumber> numbers, [Literal("]")] Token close)
        {
            Numbers = numbers.Select(number => number.Value).ToList();
        }

        [Nonterminal]
        public NumberList([Literal("[")] Token open, [Literal("]")] Token close)
        {
            Numbers = new List<long>();
        }

        public List<long> Numbers { get; }
    }

    public class WordPattern : Pattern
    {
        public WordPattern() : base(Letters.Except(Any("if", "else"))) { }
    }

    public class Word
    {
        [Nonterminal]
        public Word(Token<WordPattern> token) { Value = token.Value; }
        public string Value { get; }
    }

    public class GrammarTests
    {
        [Theory]
        [InlineData("1 + 2 * 3", 7)]
        [InlineData(" (1 + 2) * 3 ", 9)]
        [InlineData("10 - 4 - 3", 3)]
        // Chains of a left-recursive rule used to fail or succeed depending on reflection order.
        [InlineData("1 + 2 + 3 + 4", 10)]
        [InlineData("1 + 2 - 3", 0)]
        [InlineData("2 * 3 * 4 + 1", 25)]
        public void ParsesLeftRecursiveChains(string source, long expected)
        {
            Assert.Equal(expected, Parser.Parse<ICalcExpression>(source).Evaluate());
        }

        [Fact]
        public void ParsesIncrementally()
        {
            Parser<ICalcExpression> parser = new Parser<ICalcExpression>();
            parser.Write("1 + ");
            parser.Write('2');
            Assert.Equal(3, parser.Read().Evaluate());
        }

        [Fact]
        public void RejectsIncompleteInput()
        {
            Assert.ThrowsAny<Exception>(() => Parser.Parse<ICalcExpression>("1 +"));
        }

        [Fact]
        public void ParsesLongInput()
        {
            // Live parsers used to accumulate with input length (self-supporting left-recursive cycles), and
            // whitespace ambiguity doubled the paths with every term.
            string source = string.Join(" + ", Enumerable.Repeat("2 * 3", 200));
            Assert.Equal(1200, Parser.Parse<ICalcExpression>(source).Evaluate());
        }

        [Theory]
        [InlineData("[1, 2, 3]", new long[] { 1, 2, 3 })]
        [InlineData("[ 42 ]", new long[] { 42 })]
        [InlineData("[]", new long[0])]
        public void ParsesSeparatedLists(string source, long[] expected)
        {
            Assert.Equal(expected, Parser.Parse<NumberList>(source).Numbers);
        }

        [Fact]
        public void RejectsTrailingSeparator()
        {
            Assert.ThrowsAny<Exception>(() => Parser.Parse<NumberList>("[1, 2,]"));
        }

        [Theory]
        [InlineData("iffy")]
        [InlineData("elsewhere")]
        [InlineData("i")]
        public void ExceptAllowsOtherText(string source)
        {
            Assert.Equal(source, Parser.Parse<Word>(source).Value);
        }

        [Theory]
        [InlineData("if")]
        [InlineData("else")]
        public void ExceptRejectsExcludedText(string source)
        {
            Assert.ThrowsAny<Exception>(() => Parser.Parse<Word>(source));
        }
    }
}

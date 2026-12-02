using Mellow.Compilers.Patterns;

namespace Mellow.Compilers.Tests
{
    // A Token matched by [Pattern(typeof(...))] rather than Token<TPattern>.
    public class PatternAttributeToken
    {
        [Nonterminal]
        public PatternAttributeToken([Pattern(typeof(IntegerPattern))] Token digits) { Digits = digits; }
        public Token Digits { get; }
    }

    // Token positions.
    public class PositionedPair : IIgnore<WhitespacePattern>
    {
        [Nonterminal]
        public PositionedPair(Token<IntegerPattern> first, [Literal(",")] Token comma, Token<IntegerPattern> second)
        {
            First = first;
            Comma = comma;
            Second = second;
        }
        public Token First { get; }
        public Token Comma { get; }
        public Token Second { get; }
    }

    // A list whose separators are nonterminals, and one whose separators are literals.
    public interface ISign { string Symbol { get; } }

    public class PlusSign : ISign
    {
        [Nonterminal] public PlusSign([Literal("+")] Token sign) { }
        public string Symbol => "+";
    }

    public class MinusSign : ISign
    {
        [Nonterminal] public MinusSign([Literal("-")] Token sign) { }
        public string Symbol => "-";
    }

    // Overlaps with MinusSign ("-" is a prefix of "--"), so the separator itself has alternatives to settle.
    public class DoubleMinusSign : ISign
    {
        [Nonterminal] public DoubleMinusSign([Literal("--")] Token sign) { }
        public string Symbol => "--";
    }

    public class SignedSequence : IIgnore<WhitespacePattern>
    {
        [Nonterminal]
        public SignedSequence(Multiple<CalcNumber, ISign> terms) { Terms = terms; }
        public Multiple<CalcNumber, ISign> Terms { get; }
    }

    public class CommaNumbers : IIgnore<WhitespacePattern>
    {
        [Nonterminal]
        public CommaNumbers([Separator(",")] Multiple<CalcNumber, Token> numbers) { Numbers = numbers; }
        public Multiple<CalcNumber, Token> Numbers { get; }
    }

    // A list of literal tokens.
    public class Bangs
    {
        [Nonterminal]
        public Bangs([Literal("!")] IEnumerable<Token> bangs) { Count = bangs.Count(); }
        public int Count { get; }
    }

    // A generic rule: closed over the type it's asked for.
    public interface IWrapped<T> { T Inner { get; } }

    public class Wrapped<T> : IWrapped<T>
    {
        [Nonterminal]
        public Wrapped([Literal("[")] Token open, T inner, [Literal("]")] Token close) { Inner = inner; }
        public T Inner { get; }
    }

    // The ways of declaring ignored patterns.
    public class NotIgnoring
    {
        [Nonterminal] public NotIgnoring([Literal("a")] Token a, [Literal("b")] Token b) { }
    }

    public class ConstructorIgnoring
    {
        [Nonterminal, Ignore(typeof(WhitespacePattern))]
        public ConstructorIgnoring([Literal("a")] Token a, [Literal("b")] Token b) { }
    }

    [Ignore(typeof(WhitespacePattern))]
    public abstract class IgnoringBase { }

    public class InheritsIgnoring : IgnoringBase
    {
        [Nonterminal] public InheritsIgnoring([Literal("a")] Token a, [Literal("b")] Token b) { }
    }

    public class HashComment : SequencePattern
    {
        public HashComment() : base('#', Repeat(Not('\n')).Optional(), '\n') { }
    }

    [Ignore(typeof(WhitespacePattern), typeof(HashComment))]
    public class TwoIgnores
    {
        [Nonterminal] public TwoIgnores([Literal("a")] Token a, [Literal("b")] Token b) { }
    }

    // Grammar mistakes the parser should report.
    public class MissingTokenAttribute
    {
        [Nonterminal] public MissingTokenAttribute([Literal("a")] Token a, Token b) { }
    }

    public class KeywordOnNonToken
    {
        [Nonterminal] public KeywordOnNonToken([Keyword("x")] Token<IntegerPattern> value) { }
    }

    public class ParsersTests
    {
        [Fact]
        public void PatternAttributeMatchesAPattern()
        {
            PatternAttributeToken parsed = Parser.Parse<PatternAttributeToken>("123");
            Assert.Equal("123", parsed.Digits.Value);
            Assert.IsType<Token<IntegerPattern>>(parsed.Digits);
            Assert.ThrowsAny<Exception>(() => Parser.Parse<PatternAttributeToken>("12a"));
        }

        [Fact]
        public void TokensRecordWhereTheyStart()
        {
            PositionedPair pair = Parser.Parse<PositionedPair>(" 12 ,  345");
            Assert.Equal((1, "12"), (pair.First.Index, pair.First.Value));
            Assert.Equal((4, ","), (pair.Comma.Index, pair.Comma.Value));
            Assert.Equal((7, "345"), (pair.Second.Index, pair.Second.Value));
        }

        [Fact]
        public void ListsCanHaveNonterminalSeparators()
        {
            SignedSequence parsed = Parser.Parse<SignedSequence>("1 + 2 - 3 -- 4");
            Assert.Equal(new long[] { 1, 2, 3, 4 }, parsed.Terms.Select(term => term.Value));
            Assert.Equal(new[] { "+", "-", "--" }, parsed.Terms.Separators.Select(separator => separator.Symbol));
        }

        [Fact]
        public void ListsKeepTheirLiteralSeparators()
        {
            CommaNumbers parsed = Parser.Parse<CommaNumbers>("1, 2 ,3");
            Assert.Equal(new long[] { 1, 2, 3 }, parsed.Numbers.Select(number => number.Value));
            Assert.Equal(new[] { ",", "," }, parsed.Numbers.Separators.Select(separator => separator.Value));
            Assert.Equal(new[] { 1, 5 }, parsed.Numbers.Separators.Select(separator => separator.Index));
        }

        [Theory]
        [InlineData("!", 1)]
        [InlineData("!!!", 3)]
        public void ListsOfLiterals(string source, int count) => Assert.Equal(count, Parser.Parse<Bangs>(source).Count);

        [Fact]
        public void GenericRulesAreClosedOverTheRequestedType()
        {
            Assert.Equal(5, Parser.Parse<IWrapped<CalcNumber>>("[5]").Inner.Value);
            Assert.Equal(7, Parser.Parse<Wrapped<CalcNumber>>("[7]").Inner.Value);
            Assert.Equal(9, Parser.Parse<IWrapped<IWrapped<CalcNumber>>>("[[9]]").Inner.Inner.Value);
            Assert.IsType<Wrapped<CalcNumber>>(Parser.Parse<IWrapped<CalcNumber>>("[1]"));
        }

        [Fact]
        public void IgnoredPatternsCanBeDeclaredInSeveralPlaces()
        {
            Assert.ThrowsAny<Exception>(() => Parser.Parse<NotIgnoring>("a b"));
            Assert.NotNull(Parser.Parse<NotIgnoring>("ab"));

            Assert.NotNull(Parser.Parse<ConstructorIgnoring>("a  b"));
            Assert.NotNull(Parser.Parse<InheritsIgnoring>("a \t b"));
            Assert.NotNull(Parser.Parse<TwoIgnores>("a # a comment\n b"));
            Assert.NotNull(Parser.Parse<TwoIgnores>(" a#x\n#y\nb "));
        }

        [Fact]
        public void IncrementalParsingMatchesParsingAtOnce()
        {
            const string source = "12 * (3 + 4) - 5";
            Parser<ICalcExpression> parser = new Parser<ICalcExpression>();
            foreach (char character in source) parser.Write(character);
            Assert.Equal(Parser.Parse<ICalcExpression>(source).Evaluate(), parser.Read().Evaluate());
        }

        [Fact]
        public void ReadingIncompleteInputFails()
        {
            Parser<ICalcExpression> parser = new Parser<ICalcExpression>();
            Assert.Equal("Not complete: unexpected end of input at line 1, column 1", Assert.Throws<ParseException>(() => parser.Read()).Message);

            parser.Write("1 +");
            ParseException unfinished = Assert.Throws<ParseException>(() => parser.Read());
            Assert.Equal("Not complete: unexpected end of input at line 1, column 4", unfinished.Message);
            Assert.True(unfinished.IsEndOfInput);
            Assert.Equal(3, unfinished.Index);

            parser.Write(" 2");
            Assert.Equal(3, parser.Read().Evaluate());
        }

        [Fact]
        public void ReportsWhereTheInputGoesWrong()
        {
            ParseException exception = Assert.Throws<ParseException>(() => Parser.Parse<ICalcExpression>("12 * (3 +\n  ) - 5"));
            Assert.Equal("Not complete: unexpected ')' at line 2, column 3", exception.Message);
            Assert.Equal((12, 2, 3, ')'), (exception.Index, exception.Line, exception.Column, exception.Character));
            Assert.False(exception.IsEndOfInput);

            // Once every way of parsing has failed, later input is ignored and the first problem is still the one reported.
            Parser<ICalcExpression> parser = new Parser<ICalcExpression>();
            parser.Write("1 + + 2 ) ) )");
            Assert.Equal("Not complete: unexpected '+' at line 1, column 5", Assert.Throws<ParseException>(() => parser.Read()).Message);
        }

        [Fact]
        public void ReportsGrammarMistakes()
        {
            Assert.Equal("Invalid Token parameter", Assert.ThrowsAny<Exception>(() => Parser.Parse<MissingTokenAttribute>("ab")).Message);
            Assert.Equal("[Keyword] can only be used on a Token parameter", Assert.ThrowsAny<Exception>(() => Parser.Parse<KeywordOnNonToken>("x1")).Message);
        }

        [Fact]
        public void ParsesInParallel()
        {
            // The parser's caches are shared between threads; one of them once raced when two parses started together.
            Parallel.For(0, 64, i =>
            {
                Assert.Equal(i + 6, Parser.Parse<ICalcExpression>($"{i} + 2 * 3").Evaluate());
                Assert.Equal(new[] { "let x", $"y={i}" }, Parser.Parse<KeywordProgram>($"let x; y = {i}").Statements);
            });
        }

        // Guards against the slowdowns fixed earlier: the work per character must not grow with the length of the input.
        // Two measures, because they fail differently: parsers (dead cycles of them used to pile up) and parse paths
        // (routes through rules and lists, which share parsers; unmerged ambiguity multiplies these while the number of
        // parsers stays flat). Counting is steadier than timing.
        private static (double Steps, double Paths) WorkPerCharacter<T>(string source, Action<T> check)
        {
            Parser<T> parser = new Parser<T>();
            parser.Write(source);
            check(parser.Read());
            return ((double)parser.Steps / source.Length, (double)parser.Paths / source.Length);
        }

        private static void AssertConstant((double Steps, double Paths) small, (double Steps, double Paths) large)
        {
            Assert.InRange(large.Steps, small.Steps * 0.75, small.Steps * 1.25);
            Assert.InRange(large.Paths, small.Paths * 0.75, small.Paths * 1.25);
        }

        [Fact]
        public void WorkPerCharacterStaysConstantForLongExpressions()
        {
            (double, double) Measure(int terms) => WorkPerCharacter<ICalcExpression>(
                string.Join(" + ", Enumerable.Repeat("2 * (3)", terms)),
                expression => Assert.Equal(6 * terms, expression.Evaluate()));

            AssertConstant(Measure(20), Measure(400));
        }

        [Fact]
        public void WorkPerCharacterStaysConstantForLongLists()
        {
            // Whitespace after an item could belong to the item or to the list, which used to double the parse paths
            // with every item. Merging paths that reach the same point keeps them constant.
            (double, double) Measure(int statements) => WorkPerCharacter<KeywordProgram>(
                string.Join("; ", Enumerable.Repeat("let x", statements)),
                program => Assert.Equal(statements, program.Statements.Count));

            // Kept small: if the doubling came back, a long list would hang the test run rather than fail it.
            AssertConstant(Measure(3), Measure(10));
        }

        [Fact]
        public void ParsesDeeplyNestedInput()
        {
            // Each open bracket keeps a parser chain alive, so work grows with nesting depth, but moderate nesting is fine.
            const int depth = 100;
            string source = new string('(', depth) + "1" + new string(')', depth);
            Assert.Equal(1, Parser.Parse<ICalcExpression>(source).Evaluate());
        }
    }
}

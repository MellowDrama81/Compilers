using Mellow.Compilers.Patterns;

namespace Mellow.Compilers.Tests
{
    // A grammar that's ambiguous without word boundaries: "letter" could be the name "letter",
    // or the keyword "let" followed by the name "ter".
    public class KeywordName : Pattern
    {
        public KeywordName() : base(Letters.Except(Any("let", "stop"))) { }
    }

    [Ignore(typeof(WhitespacePattern))]
    public interface IKeywordStatement { string Describe(); }

    public class LetStatement : IKeywordStatement
    {
        [Nonterminal]
        public LetStatement([Keyword("let")] Token keyword, Token<KeywordName> name) { Name = name.Value; }
        public string Name { get; }
        public string Describe() => $"let {Name}";
    }

    public class AssignStatement : IKeywordStatement
    {
        [Nonterminal]
        public AssignStatement(Token<KeywordName> name, [Literal("=")] Token equals, Token<IntegerPattern> value) { Name = name.Value; Value = value.Value; }
        public string Name { get; }
        public string Value { get; }
        public string Describe() => $"{Name}={Value}";
    }

    public class NameStatement : IKeywordStatement
    {
        [Nonterminal]
        public NameStatement(Token<KeywordName> name) { Name = name.Value; }
        public string Name { get; }
        public string Describe() => $"name {Name}";
    }

    // A rule that ends with a keyword: the condition passes up to the rule that contains it.
    public class StopStatement : IKeywordStatement
    {
        [Nonterminal]
        public StopStatement([Keyword("stop")] Token keyword) { }
        public string Describe() => "stop";
    }

    // A keyword followed by punctuation needs no space.
    public class CallStatement : IKeywordStatement
    {
        [Nonterminal]
        public CallStatement([Keyword("call")] Token keyword, [Literal("(")] Token open, [Literal(")")] Token close) { }
        public string Describe() => "call()";
    }

    // Extra word characters: "$" continues a word, so "go$" isn't the keyword "go".
    public class GoStatement : IKeywordStatement
    {
        [Nonterminal]
        public GoStatement([Keyword("go", "$")] Token keyword, [Literal("$")] Token dollar) { }
        public string Describe() => "go $";
    }

    // A keyword between two names: it can't start straight after a word character either, so "xhas y" isn't "x has y".
    public class HasStatement : IKeywordStatement
    {
        [Nonterminal]
        public HasStatement(Token<KeywordName> owner, [Keyword("has")] Token keyword, Token<KeywordName> item) { Owner = owner.Value; Item = item.Value; }
        public string Owner { get; }
        public string Item { get; }
        public string Describe() => $"{Owner} has {Item}";
    }

    // NotFollowedBy: "+" can't be followed by another "+", so "a++1" isn't "a + +1", as "++" would be one operator.
    [Ignore(typeof(WhitespacePattern))]
    public interface IPlusOperand { string Describe(); }

    public class PlainOperand : IPlusOperand
    {
        [Nonterminal]
        public PlainOperand(Token<IntegerPattern> value) { Value = value.Value; }
        public string Value { get; }
        public string Describe() => Value;
    }

    public class PositiveOperand : IPlusOperand
    {
        [Nonterminal]
        public PositiveOperand([Literal("+")] Token plus, Token<IntegerPattern> value) { Value = value.Value; }
        public string Value { get; }
        public string Describe() => $"(+{Value})";
    }

    [Ignore(typeof(WhitespacePattern))]
    public class PlusStatement : IKeywordStatement
    {
        [Nonterminal]
        public PlusStatement(Token<KeywordName> name, [Literal("+", NotFollowedBy = "+")] Token plus, IPlusOperand operand) { Text = $"{name.Value}+{operand.Describe()}"; }
        public string Text { get; }
        public string Describe() => Text;
    }

    public class NotFollowedByOnPattern
    {
        [Nonterminal] public NotFollowedByOnPattern([Literal("+", NotFollowedBy = "+")] Token<IntegerPattern> value) { }
    }

    public class KeywordProgram : IIgnore<WhitespacePattern>
    {
        [Nonterminal]
        public KeywordProgram([Separator(";")] IEnumerable<IKeywordStatement> statements)
        {
            Statements = statements.Select(statement => statement.Describe()).ToList();
        }

        public List<string> Statements { get; }
    }

    public class KeywordTests
    {
        private static string Parse(string source)
        {
            try { return string.Join(" | ", Parser.Parse<KeywordProgram>(source).Statements); }
            catch (Exception) { return "ERROR"; }
        }

        [Theory]
        [InlineData("let x", "let x")]
        [InlineData("let   x", "let x")]
        // Without word boundaries, these would also parse as "let ter" and "let it = 5".
        [InlineData("letter", "name letter")]
        [InlineData("letit = 5", "letit=5")]
        [InlineData("lettuce; let x; letx = 1", "name lettuce | let x | letx=1")]
        [InlineData("letx", "name letx")]
        // A keyword at the end of a rule, and at the end of the input.
        [InlineData("stop", "stop")]
        [InlineData("stopper", "name stopper")]
        [InlineData("let a; stop", "let a | stop")]
        [InlineData("stop;stop", "stop | stop")]
        [InlineData("call()", "call()")]
        [InlineData("call ()", "call()")]
        [InlineData("calls", "name calls")]
        // A keyword can't start straight after a word character.
        [InlineData("x has y", "x has y")]
        [InlineData("xhas y", "ERROR")]
        [InlineData("xhasy", "name xhasy")]
        // A literal with NotFollowedBy.
        [InlineData("a + 1", "a+1")]
        [InlineData("a+ +1", "a+(+1)")]
        [InlineData("a + + 1", "a+(+1)")]
        [InlineData("a++1", "ERROR")]
        public void MatchesKeywordsOnlyAsWholeWords(string source, string expected)
        {
            Assert.Equal(expected, Parse(source));
        }

        [Theory]
        [InlineData("let")]           // the keyword alone: let needs a name
        [InlineData("let let")]       // keywords aren't names
        [InlineData("go$")]           // "$" is a word character for go, so "go$" isn't the keyword
        public void RejectsInvalidInput(string source)
        {
            Assert.Equal("ERROR", Parse(source));
        }

        [Fact]
        public void NotFollowedByNeedsALiteralToken()
        {
            Assert.Equal("NotFollowedBy can only be used on a [Literal] Token parameter",
                Assert.ThrowsAny<Exception>(() => Parser.Parse<NotFollowedByOnPattern>("1")).Message);
        }

        [Fact]
        public void ExtraWordCharactersDontStopSeparatedUse()
        {
            Assert.Equal("go $", Parse("go $"));
        }
    }
}

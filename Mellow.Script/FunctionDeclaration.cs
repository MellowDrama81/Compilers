using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary><c>function name(a, b) { ... }</c>, or <c>function name(a, ...rest) { ... }</c>. Declares <c>name</c> in the current scope. No trailing <c>;</c> needed.</summary>
    public class FunctionDeclaration : IClosedBlock
    {
        [Nonterminal]
        public FunctionDeclaration([Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            Name = name;
            Parameters = parameters;
            Body = body;
        }

        [Nonterminal]
        public FunctionDeclaration([Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : this(keyword, name, leftBracket, Parameters.None, rightBracket, body) { }

        public Token Keyword { get; }
        public Token<Patterns.Identifier> Name { get; }
        public Parameters Parameters { get; }
        public Block Body { get; }

        public void Run(Context context)
        {
            context.Add(Name.Value, new FunctionValue(context, Parameters, Body, FunctionKind.Normal, Name.Value));
        }
    }
}

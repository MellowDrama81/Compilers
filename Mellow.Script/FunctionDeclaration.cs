using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary><c>function name(a, b) { ... }</c>. Declares <c>name</c> in the current scope. No trailing <c>;</c> needed.</summary>
    public class FunctionDeclaration : IClosedBlock
    {
        [Nonterminal]
        public FunctionDeclaration([Literal("function")] Token keyword, [Pattern(typeof(WhitespacePattern))] Token gap, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Separator(",")] IEnumerable<Token<Patterns.Identifier>> parameters, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            Name = name;
            Parameters = parameters.Select(parameter => parameter.Value).ToArray();
            Body = body;
        }

        [Nonterminal]
        public FunctionDeclaration([Literal("function")] Token keyword, [Pattern(typeof(WhitespacePattern))] Token gap, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            Name = name;
            Parameters = Array.Empty<string>();
            Body = body;
        }

        public Token Keyword { get; }
        public Token<Patterns.Identifier> Name { get; }
        public IReadOnlyList<string> Parameters { get; }
        public Block Body { get; }

        public void Run(Context context)
        {
            context.Add(Name.Value, new FunctionValue(context, Parameters, Body));
        }
    }
}

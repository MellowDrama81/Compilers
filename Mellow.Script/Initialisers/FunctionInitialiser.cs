using Mellow.Compilers;
using Mellow.Script.Constants;
using Mellow.Script.Values;

namespace Mellow.Script.Initialisers
{
    /// <summary>An anonymous function expression: <c>function(a, b) { ... }</c>.</summary>
    public class FunctionInitialiser : IConstant
    {
        [Nonterminal]
        public FunctionInitialiser([Literal("function")] Token keyword, [Literal("(")] Token leftBracket, [Separator(",")] IEnumerable<Token<Patterns.Identifier>> parameters, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            Parameters = parameters.Select(parameter => parameter.Value).ToArray();
            Body = body;
        }

        [Nonterminal]
        public FunctionInitialiser([Literal("function")] Token keyword, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            Parameters = Array.Empty<string>();
            Body = body;
        }

        public Token Keyword { get; }
        public IReadOnlyList<string> Parameters { get; }
        public Block Body { get; }

        public IValue Resolve(Context context) => new FunctionValue(context, Parameters, Body);
    }
}

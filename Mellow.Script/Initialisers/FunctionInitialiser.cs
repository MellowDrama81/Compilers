using Mellow.Compilers;
using Mellow.Script.Constants;
using Mellow.Script.Values;

namespace Mellow.Script.Initialisers
{
    /// <summary>An anonymous function expression: <c>function(a, b) { ... }</c>, or <c>function(a, ...rest) { ... }</c>.</summary>
    public class FunctionInitialiser : IConstant, INamedDefinition
    {
        [Nonterminal]
        public FunctionInitialiser([Keyword("function")] Token keyword, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
        {
            Keyword = keyword;
            Parameters = parameters;
            Body = body;
        }

        [Nonterminal]
        public FunctionInitialiser([Keyword("function")] Token keyword, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : this(keyword, leftBracket, Parameters.None, rightBracket, body) { }

        public Token Keyword { get; }
        public Parameters Parameters { get; }
        public Block Body { get; }

        public IValue Resolve(Context context) => new FunctionValue(context, Parameters, Body);

        public IValue Resolve(Context context, string name) => new FunctionValue(context, Parameters, Body, FunctionKind.Normal, name);
    }
}

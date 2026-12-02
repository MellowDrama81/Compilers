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
            : this(keyword, parameters, body, FunctionMode.Normal) { }

        [Nonterminal]
        public FunctionInitialiser([Keyword("function")] Token keyword, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : this(keyword, Parameters.None, body, FunctionMode.Normal) { }

        protected FunctionInitialiser(Token keyword, Parameters parameters, Block body, FunctionMode mode)
        {
            Keyword = keyword;
            Parameters = parameters;
            Body = body;
            Mode = mode;
        }

        public Token Keyword { get; }
        public Parameters Parameters { get; }
        public Block Body { get; }

        /// <summary>Whether it makes a generator or async function.</summary>
        public FunctionMode Mode { get; }

        public IValue Resolve(Context context) => Resolve(context, "");

        public IValue Resolve(Context context, string name) => new FunctionValue(context, Parameters, Body, FunctionKind.Normal, name, mode: Mode);
    }

    /// <summary><c>function* (a, b) { ... }</c>: an anonymous generator function.</summary>
    public class GeneratorInitialiser : FunctionInitialiser
    {
        [Nonterminal]
        public GeneratorInitialiser([Keyword("function")] Token keyword, [Literal("*")] Token star, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.Generator) { }

        [Nonterminal]
        public GeneratorInitialiser([Keyword("function")] Token keyword, [Literal("*")] Token star, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.Generator) { }
    }

    /// <summary><c>async function (a, b) { ... }</c>: an anonymous async function.</summary>
    public class AsyncFunctionInitialiser : FunctionInitialiser
    {
        [Nonterminal]
        public AsyncFunctionInitialiser([Keyword("async")] Token async, [Keyword("function")] Token keyword, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.Async) { }

        [Nonterminal]
        public AsyncFunctionInitialiser([Keyword("async")] Token async, [Keyword("function")] Token keyword, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.Async) { }
    }
}

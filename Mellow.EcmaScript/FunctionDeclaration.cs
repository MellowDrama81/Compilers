using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary><c>function name(a, b) { ... }</c>, or <c>function name(a, ...rest) { ... }</c>. Declares <c>name</c> in the current scope. No trailing <c>;</c> needed.</summary>
    public class FunctionDeclaration : IClosedBlock, IHoistedStatement
    {
        [Nonterminal]
        public FunctionDeclaration([Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : this(keyword, name, parameters, body, FunctionMode.Normal) { }

        [Nonterminal]
        public FunctionDeclaration([Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : this(keyword, name, Parameters.None, body, FunctionMode.Normal) { }

        protected FunctionDeclaration(Token keyword, Token<Patterns.Identifier> name, Parameters parameters, Block body, FunctionMode mode)
        {
            Keyword = keyword;
            Name = name;
            Parameters = parameters;
            Body = body;
            Mode = mode;
        }

        public Token Keyword { get; }
        public Token<Patterns.Identifier> Name { get; }
        public Parameters Parameters { get; }
        public Block Body { get; }

        /// <summary>Whether it declares a generator or async function.</summary>
        public FunctionMode Mode { get; }

        public void Run(Context context)
        {
            context.Add(Name.Value, new FunctionValue(context, Parameters, Body, FunctionKind.Normal, Name.Value, mode: Mode));
        }

        /// <summary>Function declarations are hoisted: created when their block starts.</summary>
        public bool IsHoisted => true;

        public void Hoist(Context context) => Run(context);
    }

    /// <summary><c>function* name(a, b) { ... }</c>: a generator function (see <see cref="GeneratorValue"/>). Hoisted like any function declaration.</summary>
    public class GeneratorDeclaration : FunctionDeclaration
    {
        [Nonterminal]
        public GeneratorDeclaration([Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, name, parameters, body, FunctionMode.Generator) { }

        [Nonterminal]
        public GeneratorDeclaration([Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, name, Parameters.None, body, FunctionMode.Generator) { }
    }

    /// <summary><c>async function name(a, b) { ... }</c>: an async function, which gives a promise. Hoisted like any function declaration.</summary>
    public class AsyncFunctionDeclaration : FunctionDeclaration
    {
        [Nonterminal]
        public AsyncFunctionDeclaration([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, name, parameters, body, FunctionMode.Async) { }

        [Nonterminal]
        public AsyncFunctionDeclaration([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, name, Parameters.None, body, FunctionMode.Async) { }
    }

    /// <summary><c>async function* name(a, b) { ... }</c>: an async generator function (see <see cref="AsyncGeneratorValue"/>). Hoisted like any function declaration.</summary>
    public class AsyncGeneratorDeclaration : FunctionDeclaration
    {
        [Nonterminal]
        public AsyncGeneratorDeclaration([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, name, parameters, body, FunctionMode.AsyncGenerator) { }

        [Nonterminal]
        public AsyncGeneratorDeclaration([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, name, Parameters.None, body, FunctionMode.AsyncGenerator) { }
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Constants;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Initialisers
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

        protected FunctionInitialiser(Token keyword, Parameters parameters, Block body, FunctionMode mode, string? ownName = null)
        {
            Keyword = keyword;
            Parameters = parameters;
            Body = body;
            Mode = mode;
            OwnName = ownName;
        }

        /// <summary>The name written after <c>function</c>, for a named function expression, or null.</summary>
        public string? OwnName { get; }

        public Token Keyword { get; }
        public Parameters Parameters { get; }
        public Block Body { get; }

        /// <summary>Whether it makes a generator or async function.</summary>
        public FunctionMode Mode { get; }

        public IValue Resolve(Context context) => Resolve(context, "");

        public IValue Resolve(Context context, string name)
        {
            if (OwnName is null) return new FunctionValue(context, Parameters, Body, FunctionKind.Normal, name, mode: Mode);

            // A named function expression sees its own name, in a scope of its own between it and the code around it.
            Context scope = new Context(context);
            FunctionValue function = new FunctionValue(scope, Parameters, Body, FunctionKind.Normal, OwnName, mode: Mode);
            scope.Add(OwnName, function);
            scope.MakeConstant(OwnName);
            return function;
        }
    }

    /// <summary>
    /// <c>function name(a, b) { ... }</c> as a value: a named function expression. The name is in scope inside the
    /// function, read-only, so it can call itself even if the variable it's assigned to changes; it isn't declared
    /// outside. At the start of a statement the same text is a declaration, which costs less and so wins.
    /// </summary>
    public class NamedFunctionInitialiser : FunctionInitialiser
    {
        [Nonterminal(Cost = 1)]
        public NamedFunctionInitialiser([Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.Normal, name.Value) { }

        [Nonterminal(Cost = 1)]
        public NamedFunctionInitialiser([Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.Normal, name.Value) { }

        [Nonterminal(Cost = 1)]
        public NamedFunctionInitialiser([Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.Generator, name.Value) { }

        [Nonterminal(Cost = 1)]
        public NamedFunctionInitialiser([Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.Generator, name.Value) { }
    }

    /// <summary><c>async function name(a, b) { ... }</c> as a value (see <see cref="NamedFunctionInitialiser"/>).</summary>
    public class NamedAsyncFunctionInitialiser : FunctionInitialiser
    {
        [Nonterminal(Cost = 1)]
        public NamedAsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.Async, name.Value) { }

        [Nonterminal(Cost = 1)]
        public NamedAsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.Async, name.Value) { }

        [Nonterminal(Cost = 1)]
        public NamedAsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.AsyncGenerator, name.Value) { }

        [Nonterminal(Cost = 1)]
        public NamedAsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("*")] Token star, Token<Patterns.Identifier> name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.AsyncGenerator, name.Value) { }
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
        public AsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.Async) { }

        [Nonterminal]
        public AsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.Async) { }

        /// <summary><c>async function* (a, b) { ... }</c>: an anonymous async generator function.</summary>
        [Nonterminal]
        public AsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("*")] Token star, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, parameters, body, FunctionMode.AsyncGenerator) { }

        [Nonterminal]
        public AsyncFunctionInitialiser([Keyword("async")] Token async, [SameLine, Keyword("function")] Token keyword, [Literal("*")] Token star, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(keyword, Parameters.None, body, FunctionMode.AsyncGenerator) { }
    }
}

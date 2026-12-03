using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Initialisers
{
    /// <summary>
    /// An arrow function: <c>x => x * 2</c>, <c>(a, b) => a + b</c>, <c>() => { ... }</c>, <c>({name}) => name</c>.
    /// The parameters are as for <c>function</c>. The body is a block, or an expression whose value is returned; to
    /// return an object literal, put it in brackets: <c>() => ({a: 1})</c>.
    /// </summary>
    /// <remarks>
    /// An arrow function has no <c>this</c>, <c>args</c> or <c>super</c> of its own: it uses those of the code it was
    /// written in, so <c>this</c> in a callback inside a method is still the method's object. It can't be called with
    /// <c>new</c>.
    /// </remarks>
    public class ArrowFunction : IResolvable, INamedDefinition
    {
        [Nonterminal]
        public ArrowFunction(BindingName parameter, [SameLine, Literal("=>")] Token arrow, Block body)
            : this(Parameters.Single(new BindingElement(parameter)), body) { }

        [Nonterminal]
        public ArrowFunction(BindingName parameter, [SameLine, Literal("=>")] Token arrow, IResolvable body)
            : this(Parameters.Single(new BindingElement(parameter)), ExpressionBody.From(body)) { }

        [Nonterminal]
        public ArrowFunction([Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, Block body)
            : this(parameters, body) { }

        [Nonterminal]
        public ArrowFunction([Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, IResolvable body)
            : this(parameters, ExpressionBody.From(body)) { }

        [Nonterminal]
        public ArrowFunction([Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, Block body)
            : this(Parameters.None, body) { }

        [Nonterminal]
        public ArrowFunction([Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, IResolvable body)
            : this(Parameters.None, ExpressionBody.From(body)) { }

        protected ArrowFunction(Parameters parameters, IBlock body, FunctionMode mode = FunctionMode.Normal)
        {
            Parameters = parameters;
            Body = body;
            Mode = mode;
        }

        public Parameters Parameters { get; }

        /// <summary><see cref="FunctionMode.Async"/> for an async arrow function.</summary>
        public FunctionMode Mode { get; }

        /// <summary>The body: a <see cref="Block"/>, or an expression whose value is returned.</summary>
        public IBlock Body { get; }

        public IValue Resolve(Context context) => Resolve(context, "");

        public IValue Resolve(Context context, string name) => new FunctionValue(context, Parameters, Body, FunctionKind.Arrow, name, mode: Mode);

        public override string ToString() => $"{(Mode == FunctionMode.Async ? "async " : "")}({Parameters}) => {Body}";

        /// <summary>The body for an expression; see <see cref="ExpressionBody.From"/>.</summary>
        protected static IBlock BodyFor(IResolvable expression) => ExpressionBody.From(expression);

        /// <summary>An expression body, which returns its value.</summary>
        internal sealed class ExpressionBody : IBlock
        {
            private static readonly IBlock empty = new ExpressionBody(null);

            private ExpressionBody(IResolvable? expression)
            {
                Expression = expression;
            }

            public IResolvable? Expression { get; }

            /// <summary>
            /// The body for an expression. <c>() => {}</c> also parses as returning an empty object literal; as in
            /// JavaScript, it's an empty block, so both readings must mean that.
            /// </summary>
            public static IBlock From(IResolvable expression) =>
                expression is ObjectInitialiser { Properties.Count: 0 } ? empty : new ExpressionBody(expression);

            public void Run(Context context)
            {
                if (Expression is not null) context.Return = Expression.Resolve(context);
            }

            public override string ToString() => Expression?.ToString() ?? "{}";
        }
    }

    /// <summary>
    /// An async arrow function: <c>async x => await f(x)</c>, <c>async (a, b) => { ... }</c>, <c>async () => 1</c>.
    /// Like an <c>async function</c>, it gives a promise; like any arrow function, it shares <c>this</c> with the code
    /// around it.
    /// </summary>
    public class AsyncArrowFunction : ArrowFunction
    {
        [Nonterminal]
        public AsyncArrowFunction([Keyword("async")] Token async, [SameLine] BindingName parameter, [SameLine, Literal("=>")] Token arrow, Block body)
            : base(Parameters.Single(new BindingElement(parameter)), body, FunctionMode.Async) { }

        [Nonterminal]
        public AsyncArrowFunction([Keyword("async")] Token async, [SameLine] BindingName parameter, [SameLine, Literal("=>")] Token arrow, IResolvable body)
            : base(Parameters.Single(new BindingElement(parameter)), BodyFor(body), FunctionMode.Async) { }

        [Nonterminal]
        public AsyncArrowFunction([Keyword("async")] Token async, [SameLine, Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, Block body)
            : base(parameters, body, FunctionMode.Async) { }

        [Nonterminal]
        public AsyncArrowFunction([Keyword("async")] Token async, [SameLine, Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, IResolvable body)
            : base(parameters, BodyFor(body), FunctionMode.Async) { }

        [Nonterminal]
        public AsyncArrowFunction([Keyword("async")] Token async, [SameLine, Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, Block body)
            : base(Parameters.None, body, FunctionMode.Async) { }

        [Nonterminal]
        public AsyncArrowFunction([Keyword("async")] Token async, [SameLine, Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, [SameLine, Literal("=>")] Token arrow, IResolvable body)
            : base(Parameters.None, BodyFor(body), FunctionMode.Async) { }
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Operators.Arithmetic;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// <c>yield value</c> or <c>yield</c> in a generator function: pauses it, handing <c>value</c> to the caller of
    /// <c>next()</c>, and gives whatever the next call to <c>next(x)</c> passes. Like assignment, it binds loosely:
    /// <c>yield a + b</c> yields the sum.
    /// </summary>
    /// <remarks>Generator bodies run on the resumable interpreter (<see cref="Coroutines.Resumable"/>), which handles this node.</remarks>
    public class Yield : IResolvable
    {
        [Nonterminal]
        public Yield([Keyword("yield")] Token keyword) { }

        [Nonterminal]
        public Yield([Keyword("yield")] Token keyword, [SameLine] IResolvable value)
        {
            Value = value;
        }

        /// <summary>What's yielded, or <c>null</c> for <c>undefined</c>.</summary>
        public IResolvable? Value { get; }

        /// <summary>Only reached outside a generator, since generators run on the resumable interpreter.</summary>
        public IValue Resolve(Context context) =>
            throw new ScriptException(new ErrorValue("SyntaxError", "yield is only valid in generator functions"));

        public override string ToString() => Value is null ? "yield" : $"yield {Value}";
    }

    /// <summary>
    /// <c>yield* iterable</c>: yields each item of another iterable in turn. For a generator, it passes on what the
    /// caller sends with <c>next</c>, <c>throw</c> and <c>return</c>, and gives the generator's return value.
    /// </summary>
    public class YieldDelegate : IResolvable
    {
        [Nonterminal]
        public YieldDelegate([Keyword("yield")] Token keyword, [SameLine, Literal("*")] Token star, IResolvable value)
        {
            Value = value;
        }

        public IResolvable Value { get; }

        public IValue Resolve(Context context) =>
            throw new ScriptException(new ErrorValue("SyntaxError", "yield is only valid in generator functions"));

        public override string ToString() => $"yield* {Value}";
    }

    /// <summary>
    /// <c>await value</c> in an async function, or at the top level of a program: pauses until the promise settles,
    /// then gives its value, or throws its reason. A value that isn't a promise is treated as one that's already
    /// fulfilled. Binds like the other unary operators: <c>await a + b</c> adds <c>b</c> to the awaited <c>a</c>.
    /// </summary>
    public class Await : IUnary
    {
        [Nonterminal]
        public Await([Keyword("await")] Token keyword, IUnary value)
        {
            Value = value;
        }

        public IUnary Value { get; }

        public IValue Resolve(Context context) =>
            throw new ScriptException(new ErrorValue("SyntaxError", "await is only valid in async functions and at the top level of a program"));

        public override string ToString() => $"await {Value}";
    }
}

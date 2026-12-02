using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>Convenience entry points for parsing and running Mellow.Script source.</summary>
    public static class Interpreter
    {
        /// <summary>Parses a program: a <c>{ ... }</c> block.</summary>
        /// <remarks>
        /// A newline is added to the end of <paramref name="source"/>, so a <c>//</c> comment on the last line doesn't
        /// need one. Line comments include their terminating newline (see <see cref="Patterns.LineComment"/>).
        /// </remarks>
        public static Block Parse(string source) => Parser.Parse<Block>(source + "\n");

        /// <summary>Parses an expression, such as <c>1 + 2</c> or <c>a = 1, a + 1</c>. Like <see cref="Parse"/>, adds a trailing newline.</summary>
        public static IExpression ParseExpression(string source) => Parser.Parse<IExpression>(source + "\n");

        /// <summary>
        /// Parses and runs a program, returning its <c>return</c> value (or <c>undefined</c> if it doesn't return).
        /// Pass a <paramref name="context"/> to give the script variables, or to inspect them afterwards.
        /// </summary>
        public static IValue Run(string source, Context? context = null)
        {
            context ??= new Context();
            Parse(source).Run(context);
            return context.Return ?? UndefinedValue.Instance;
        }

        /// <summary>Parses and evaluates an expression, then runs any jobs it scheduled, as <see cref="Run"/> does.</summary>
        public static IValue Evaluate(string source, Context? context = null)
        {
            IExpression expression = ParseExpression(source);
            using IDisposable loop = EventLoop.Begin();
            IValue result = expression.Resolve(context ?? new Context());
            EventLoop.Current.RunUntilIdle();
            return result;
        }
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>Convenience entry points for parsing and running Mellow.EcmaScript source.</summary>
    public static class Interpreter
    {
        /// <summary>
        /// Parses a program: statements, as in a JavaScript file, or a <c>{ ... }</c> block, which is the same thing
        /// with braces around it.
        /// </summary>
        /// <remarks>
        /// <para>A newline is added to the end of <paramref name="source"/>, so a <c>//</c> comment on the last line doesn't
        /// need one (line comments include their terminating newline, see <see cref="Patterns.LineComment"/>), and the
        /// last statement needs no <c>;</c>.</para>
        /// <para>As in JavaScript, a <c>}</c> that can't be parsed where it is ends the statement before it, as if there
        /// were a <c>;</c>: <c>if (done) return }</c>. The grammar handles a line break, and the last statement in a
        /// block, itself; for a <c>}</c> anywhere else, a <c>;</c> is put before it and the program parsed again.</para>
        /// </remarks>
        public static Block Parse(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return new Block(Array.Empty<IBlock>());

            string text = source + "\n";
            List<int> inserted = new List<int>();
            ParseException? previous = null;
            while (true)
            {
                try
                {
                    return Parser.Parse<Script>(text).ToBlock();
                }
                catch (ParseException exception)
                {
                    // A ; that didn't help: the problem is the one before it.
                    if (previous is not null && exception.Index == inserted[^1]) throw Relocate(previous, source, inserted.Take(inserted.Count - 1));
                    if (exception.Character != '}' || inserted.Count >= 10_000) throw Relocate(exception, source, inserted);

                    previous = exception;
                    text = text.Insert(exception.Index, ";");
                    inserted.Add(exception.Index);
                }
            }
        }

        /// <summary>
        /// The error at its place in the source as written: without the <c>;</c>s put in at <paramref name="inserted"/>
        /// (indexes in the text as it was after each), which would otherwise shift its index and column.
        /// </summary>
        private static ParseException Relocate(ParseException exception, string source, IEnumerable<int> inserted)
        {
            int index = exception.Index - inserted.Count(position => position < exception.Index);
            if (index == exception.Index) return exception;
            index = Math.Min(index, source.Length);
            int line = 1 + source.Take(index).Count(character => character == '\n');
            int lineStart = index == 0 ? 0 : source.LastIndexOf('\n', index - 1) + 1;
            int column = index - lineStart + 1;
            return exception.IsEndOfInput
                ? ParseException.EndOfInput(index, line, column)
                : ParseException.Unexpected(exception.Character!.Value, index, line, column);
        }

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

        /// <summary>
        /// Lets scripts run text as code, with <c>eval(code)</c> and <c>Function(...params, body)</c>, until the result is
        /// disposed. They're off otherwise, since a script that builds code from its input can be tricked into running
        /// something else. Like <see cref="EventLoop.UseTimers"/>, the setting follows the current thread and its async
        /// continuations.
        /// </summary>
        public static IDisposable AllowEval() => Builtins.Evaluation.Allow();

        /// <summary>Parses and evaluates an expression, then runs any jobs it scheduled, as <see cref="Run"/> does.</summary>
        public static IValue Evaluate(string source, Context? context = null)
        {
            IExpression expression = ParseExpression(source);
            using IDisposable loop = EventLoop.Begin();
            using IDisposable realm = Realm.Begin();
            int depth = CallStack.Depth;
            try
            {
                IValue result = expression.Resolve(context ?? new Context());
                EventLoop.Current.RunUntilIdle();
                return result;
            }
            finally
            {
                CallStack.TrimTo(depth);
            }
        }
    }
}

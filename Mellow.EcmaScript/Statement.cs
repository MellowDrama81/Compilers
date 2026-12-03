using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>A statement terminated by <c>;</c>: <c>return x;</c>, or any expression such as <c>a = 1;</c> or <c>f(x);</c>.</summary>
    public class Statement : IClosedBlock
    {
        [Nonterminal]
        public Statement(IExecutable executable, StatementEnd end)
        {
            Body = executable;
            End = end;
        }

        [Nonterminal]
        public Statement(IExpression expression, StatementEnd end)
        {
            Body = expression;
            End = end;
        }

        /// <summary>A statement that ends at the <c>}</c> of its block, without a <c>;</c> (see <see cref="FinalStatement"/>).</summary>
        internal Statement(ISourceNode body)
        {
            Body = body;
        }

        /// <summary>Either an <see cref="IExecutable"/> or an <see cref="IExpression"/>.</summary>
        public ISourceNode Body { get; }

        /// <summary>The <c>;</c> or line break that ends it, or null if it ends at its block's <c>}</c>.</summary>
        public StatementEnd? End { get; }

        public void Run(Context context)
        {
            switch (Body)
            {
                case IExecutable executable: executable.Execute(context); break;
                case IExpression expression: expression.Resolve(context); break;
            }
        }
    }

    /// <summary>
    /// What ends a statement: a <c>;</c>, or a line break, as JavaScript's automatic semicolon insertion allows. Ending
    /// at a line break costs 1 (see <see cref="NonterminalAttribute.Cost"/>), so it's only how a statement ends when the
    /// next line can't carry it on: <c>a = b</c> followed by <c>(c)</c> on the next line is one statement, <c>a = b(c)</c>,
    /// as in JavaScript.
    /// </summary>
    public class StatementEnd : ISourceNode
    {
        [Nonterminal]
        public StatementEnd([Literal(";")] Token semicolon) { }

        [Nonterminal(Cost = 1)]
        public StatementEnd(Token<Patterns.LineEnd> lineEnd)
        {
            IsLineBreak = true;
        }

        /// <summary>Whether it's a line break rather than a <c>;</c>.</summary>
        public bool IsLineBreak { get; }
    }

    /// <summary>
    /// The last statement in a block, without a <c>;</c> before the <c>}</c>: <c>{ return x }</c>. As in JavaScript, a
    /// <c>}</c> ends a statement. It costs 1, like a statement ended by a line break.
    /// </summary>
    public class FinalStatement : ISourceNode
    {
        [Nonterminal(Cost = 1)]
        public FinalStatement(IExecutable executable)
        {
            Statement = new Statement(executable);
        }

        [Nonterminal(Cost = 1)]
        public FinalStatement(IExpression expression)
        {
            Statement = new Statement(expression);
        }

        public Statement Statement { get; }
    }

    /// <summary>A lone <c>;</c>, which does nothing.</summary>
    public class EmptyStatement : IClosedBlock
    {
        [Nonterminal]
        public EmptyStatement([Literal(";")] Token end)
        {
            End = end;
        }

        public Token End { get; }

        public void Run(Context context) { }
    }
}

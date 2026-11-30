using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>A statement terminated by <c>;</c>: <c>return x;</c>, or any expression such as <c>a = 1;</c> or <c>f(x);</c>.</summary>
    public class Statement : IClosedBlock
    {
        [Nonterminal]
        public Statement(IExecutable executable, [Literal(";")] Token end)
        {
            Body = executable;
            End = end;
        }

        [Nonterminal]
        public Statement(IResolvable expression, [Literal(";")] Token end)
        {
            Body = expression;
            End = end;
        }

        /// <summary>Either an <see cref="IExecutable"/> or an <see cref="IResolvable"/> expression.</summary>
        public ISourceNode Body { get; }
        public Token End { get; }

        public void Run(Context context)
        {
            switch (Body)
            {
                case IExecutable executable: executable.Execute(context); break;
                case IResolvable expression: expression.Resolve(context); break;
            }
        }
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

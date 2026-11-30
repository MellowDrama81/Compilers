using Mellow.Compilers;

namespace Mellow.Script
{
    public enum Jump
    {
        None,
        Break,
        Continue,
    }
}

namespace Mellow.Script.ControlFlow
{
    /// <summary><c>break</c>: leaves the innermost loop.</summary>
    public class Break : IExecutable
    {
        [Nonterminal]
        public Break([Literal("break")] Token keyword)
        {
            Keyword = keyword;
        }

        public Token Keyword { get; }

        public void Execute(Context context) => context.Jump = Jump.Break;
    }

    /// <summary><c>continue</c>: skips to the next iteration of the innermost loop.</summary>
    public class Continue : IExecutable
    {
        [Nonterminal]
        public Continue([Literal("continue")] Token keyword)
        {
            Keyword = keyword;
        }

        public Token Keyword { get; }

        public void Execute(Context context) => context.Jump = Jump.Continue;
    }
}

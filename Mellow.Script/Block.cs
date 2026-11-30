using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary><c>{ statements }</c>. Runs its statements in a new scope.</summary>
    public class Block : IClosedBlock
    {
        [Nonterminal]
        public Block([Literal("{")] Token left, IEnumerable<IBlock> children, [Literal("}")] Token right)
        {
            Children = children.ToArray().AsReadOnly();
            Left = left;
            Right = right;
        }

        [Nonterminal]
        public Block([Literal("{")] Token left, [Literal("}")] Token right)
        {
            Children = Array.Empty<IBlock>().AsReadOnly();
            Left = left;
            Right = right;
        }

        public Token Left { get; }
        public Token Right { get; }
        public IReadOnlyCollection<IBlock> Children { get; }

        public void Run(Context context)
        {
            Context innerContext = new Context(context);
            foreach (IBlock child in Children)
            {
                child.Run(innerContext);
                if (innerContext.Return is not null)
                {
                    context.Return = innerContext.Return;
                    return;
                }
            }
        }
    }
}

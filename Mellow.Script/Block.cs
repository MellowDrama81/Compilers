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

        /// <summary>The <c>let</c> and <c>const</c> names declared directly in this block, worked out on first use.</summary>
        private string[]? lexicalNames;

        public void Run(Context context)
        {
            Context innerContext = new Context(context);

            // let and const names exist, uninitialised, from the start of the block (their temporal dead zone).
            VariableDeclaration.Hoist(innerContext, lexicalNames ??= VariableDeclaration.LexicalNames(Children));

            // Function declarations are hoisted, as in JavaScript: they're created when the block starts, so code can
            // call a function declared further down, and two functions can call each other.
            foreach (IBlock child in Children)
            {
                if (child is FunctionDeclaration declaration) declaration.Run(innerContext);
            }

            foreach (IBlock child in Children)
            {
                if (child is FunctionDeclaration) continue;
                child.Run(innerContext);
                if (innerContext.Interrupted)
                {
                    // The caller's root context has no parent, so a jump reaching it wasn't inside any loop.
                    if (context.Parent is null && innerContext.Jump != Jump.None)
                        throw new Exception(innerContext.UnhandledJumpMessage());

                    context.TakeInterruption(innerContext);
                    return;
                }
            }
        }
    }
}

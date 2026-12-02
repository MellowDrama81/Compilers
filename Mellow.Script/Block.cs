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

        /// <summary>The <c>let</c>, <c>const</c> and <c>class</c> names declared directly in this block, worked out on first use.</summary>
        private string[]? lexicalNames;

        internal string[] LexicalNames => lexicalNames ??= VariableDeclaration.LexicalNames(Children);

        /// <summary>
        /// Runs the block. In a scope with no parent, it's a whole program: once its code has finished, the jobs its
        /// promises and timers scheduled run too (see <see cref="EventLoop"/>), and it can use <c>await</c> at the top
        /// level, which makes it wait for each promise in turn.
        /// </summary>
        public void Run(Context context)
        {
            if (context.Parent is null)
                RunProgram(context);
            else
                RunBody(context);
        }

        private void RunProgram(Context context)
        {
            using IDisposable loop = EventLoop.Begin();

            if (!Coroutines.Suspendable.ContainsAtTopLevel(this))
            {
                RunBody(context);
                EventLoop.Current.RunUntilIdle();
                return;
            }

            PromiseValue done = Coroutines.AsyncFunction.Start(this, context);
            done.Subscribe(_ => { }, _ => { });
            EventLoop.Current.RunUntilIdle();
            if (done.IsRejected) throw new ScriptException(done.Result);
            if (done.IsPending)
                throw new ScriptException(new ErrorValue("Error", "The program is awaiting a promise that never settles"));
        }

        private void RunBody(Context context)
        {
            Context innerContext = new Context(context);

            // let and const names exist, uninitialised, from the start of the block (their temporal dead zone).
            VariableDeclaration.Hoist(innerContext, LexicalNames);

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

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

        /// <summary><c>{ a(); return b }</c>: the last statement needs no <c>;</c> before the <c>}</c>, as in JavaScript.</summary>
        [Nonterminal]
        public Block([Literal("{")] Token left, IEnumerable<IBlock> children, FinalStatement last, [Literal("}")] Token right)
            : this(left, children.Append(last.Statement), right) { }

        [Nonterminal]
        public Block([Literal("{")] Token left, FinalStatement last, [Literal("}")] Token right)
            : this(left, new IBlock[] { last.Statement }, right) { }

        /// <summary>A program's statements, which aren't in braces (see <see cref="Script"/>).</summary>
        internal Block(IEnumerable<IBlock> children)
        {
            Children = children.ToArray().AsReadOnly();
        }

        /// <summary>The braces, or null for a program written without them.</summary>
        public Token? Left { get; }
        public Token? Right { get; }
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
            {
                RunProgram(context);
                return;
            }

            // The rest is the usual case, kept in this method rather than a helper: a block runs at every level of
            // recursion, and a second stack frame per level would limit how deep scripts can recurse.
            Context innerContext = new Context(context);

            // let and const names exist, uninitialised, from the start of the block (their temporal dead zone).
            VariableDeclaration.Hoist(innerContext, LexicalNames);

            // Function declarations are hoisted, as in JavaScript: they're created when the block starts, so code can
            // call a function declared further down, and two functions can call each other.
            // Function declarations and imports are hoisted, as in JavaScript: they're done when the block starts, so code
            // can call a function declared further down, and two functions can call each other.
            foreach (IBlock child in Children)
            {
                if (child is IHoistedStatement { IsHoisted: true } hoisted) hoisted.Hoist(innerContext);
            }

            foreach (IBlock child in Children)
            {
                if (child is IHoistedStatement { IsHoisted: true }) continue;
                child.Run(innerContext);
                if (innerContext.Interrupted)
                {
                    context.TakeInterruption(innerContext);
                    return;
                }
            }
        }

        private void RunProgram(Context context)
        {
            using IDisposable loop = EventLoop.Begin();
            using IDisposable realm = Realm.Begin();
            int depth = CallStack.Depth;
            try
            {
                RunProgramBody(context);
            }
            finally
            {
                CallStack.TrimTo(depth);
            }
        }

        private void RunProgramBody(Context context)
        {
            if (!Coroutines.Suspendable.ContainsAtTopLevel(this))
            {
                // Run as an ordinary block in a scope between it and the host's, which catches what reaches the top.
                Context program = new Context(context);
                Run(program);

                // A break or continue that got here wasn't inside any loop.
                if (program.Jump != Jump.None) throw new Exception(program.UnhandledJumpMessage());
                context.TakeInterruption(program);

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
    }
}

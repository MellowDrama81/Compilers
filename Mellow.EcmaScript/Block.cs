using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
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

        internal string[] LexicalNames => lexicalNames ?? FindLexicalNames();

        /// <summary>
        /// Works out <see cref="LexicalNames"/>. A name declared with <c>let</c>, <c>const</c> or <c>class</c> can't also
        /// be declared with <c>var</c> in the same block, or a block inside it, as in JavaScript.
        /// </summary>
        private string[] FindLexicalNames()
        {
            string[] names = VariableDeclaration.LexicalNames(Children);
            string? clash = names.Intersect(VarNames).FirstOrDefault();
            if (clash is not null) throw new Exception($"{clash} already declared");
            return lexicalNames = names;
        }

        /// <summary>The <c>var</c> names declared anywhere in this block, for a function or program whose body it is.</summary>
        private string[]? varNames;

        internal string[] VarNames => varNames ??= VariableDeclaration.VarNames(Children);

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

            // Keep execution in this stack frame: recursive script calls reach this method at each level.
            Context innerContext = context.BlockScope ?? new Context(context);
            // let and const names exist, uninitialised, from the start of the block (their temporal dead zone).
            VariableDeclaration.Hoist(innerContext, LexicalNames);

            // Function declarations and imports are established before statements run.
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
                program.DeclareVars(VarNames);
                Run(program);

                // A break or continue that got here wasn't inside any loop.
                if (program.Jump != Jump.None) throw new Exception(program.UnhandledJumpMessage());
                context.TakeInterruption(program);

                EventLoop.Current.RunUntilIdle();
                return;
            }

            context.DeclareVars(VarNames);
            PromiseValue done = Coroutines.AsyncFunction.Start(this, context);
            done.Subscribe(_ => { }, _ => { });
            EventLoop.Current.RunUntilIdle();
            if (done.IsRejected) throw new ScriptException(done.Result);
            if (done.IsPending)
                throw new ScriptException(new ErrorValue("Error", "The program is awaiting a promise that never settles"));
        }
    }
}

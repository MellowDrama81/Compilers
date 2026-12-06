using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.EcmaScript.Values;
using System.Runtime.ExceptionServices;

namespace Mellow.EcmaScript.ControlFlow
{
    /// <summary><c>throw value</c>. Any value can be thrown; JavaScript-style error objects are <c>{ message: "..." }</c>.</summary>
    public class Throw : IExecutable
    {
        [Nonterminal]
        public Throw([Keyword("throw")] Token keyword, [SameLine] IExpression value)
        {
            Keyword = keyword;
            Value = value;
        }

        public Token Keyword { get; }
        public IExpression Value { get; }

        public void Execute(Context context) => throw new ScriptException(Value.Resolve(context));
    }

    /// <summary>
    /// <c>try { } catch (e) { }</c>, <c>try { } finally { }</c> or <c>try { } catch (e) { } finally { }</c>.
    /// The catch binding is optional: <c>catch { }</c>.
    /// </summary>
    public class Try : IClosedBlock
    {
        [Nonterminal]
        public Try([Keyword("try")] Token keyword, Block body, CatchClause catchClause)
            : this(body, catchClause, null) { }

        [Nonterminal]
        public Try([Keyword("try")] Token keyword, Block body, FinallyClause finallyClause)
            : this(body, null, finallyClause) { }

        [Nonterminal]
        public Try([Keyword("try")] Token keyword, Block body, CatchClause catchClause, FinallyClause finallyClause)
            : this(body, catchClause, finallyClause) { }

        private Try(Block body, CatchClause? catchClause, FinallyClause? finallyClause)
        {
            Body = body;
            Catch = catchClause;
            Finally = finallyClause;
        }

        public Block Body { get; }
        public CatchClause? Catch { get; }
        public FinallyClause? Finally { get; }

        public void Run(Context context)
        {
            // An exception still to be rethrown once the finally block has run.
            Exception? pending = null;

            // Calls the exception unwound are still on the call stack, so it's trimmed back to here (see CallStack).
            int depth = CallStack.Depth;
            Exception? caught = null;
            try
            {
                Body.Run(context);
            }
            catch (Exception exception)
            {
                CallStack.TrimTo(depth);
                caught = exception;
            }

            // The catch clause runs after the .NET catch block, which runs before the frames above it unwind: after stack
            // exhaustion the clause would have no stack left.
            if (caught is not null && Catch is not null)
            {
                try
                {
                    Catch.Run(context, caught);
                }
                catch (Exception fromCatch)
                {
                    CallStack.TrimTo(depth);
                    pending = fromCatch;
                }
            }
            else pending = caught;

            // Not a C# finally: as in JavaScript, a return, break or continue in the finally block discards a pending
            // exception, which C# can't do once an exception is unwinding.
            if (Finally is not null)
            {
                IValue? pendingReturn = context.Return;
                Jump pendingJump = context.Jump;
                string? pendingLabel = context.JumpLabel;
                context.Return = null;
                context.ClearJump();

                // If this throws, the new exception replaces the pending one, as in JavaScript.
                Finally.Body.Run(context);

                // The finally block's own return, break or continue wins over whatever was pending.
                if (context.Interrupted) return;

                context.Return = pendingReturn;
                context.SetJump(pendingJump, pendingLabel);
            }

            if (pending is not null)
                ExceptionDispatchInfo.Capture(pending).Throw();
        }
    }

    /// <summary><c>catch (name) { }</c>, <c>catch ({message}) { }</c> or <c>catch { }</c>.</summary>
    public class CatchClause : ISourceNode
    {
        [Nonterminal]
        public CatchClause([Keyword("catch")] Token keyword, [Literal("(")] Token leftBracket, IBindingTarget binding, [Literal(")")] Token rightBracket, Block body)
        {
            Binding = binding;
            Body = body;
        }

        [Nonterminal]
        public CatchClause([Keyword("catch")] Token keyword, Block body)
        {
            Body = body;
        }

        /// <summary>What the caught value is bound to: a name, or a pattern such as <c>{message}</c>; or <c>null</c>.</summary>
        public IBindingTarget? Binding { get; }
        public Block Body { get; }

        public void Run(Context context, Exception exception)
        {
            // The caught value is scoped to the catch block.
            Context catchContext = new Context(context);
            Binding?.Bind(catchContext, ScriptException.ToValue(exception));

            Body.Run(catchContext);
            context.TakeInterruption(catchContext);
        }
    }

    /// <summary><c>finally { }</c>.</summary>
    public class FinallyClause : ISourceNode
    {
        [Nonterminal]
        public FinallyClause([Keyword("finally")] Token keyword, Block body)
        {
            Body = body;
        }

        public Block Body { get; }
    }
}

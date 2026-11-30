using Mellow.Compilers;
using Mellow.Script.Operators;
using Mellow.Script.Values;

namespace Mellow.Script.ControlFlow
{
    public abstract class WhileLoop : ILabelledLoop
    {
        protected WhileLoop(IResolvable condition, IBlock body)
        {
            Condition = condition;
            Body = body;
        }

        public IResolvable Condition { get; }
        public IBlock Body { get; }

        public void Run(Context context) => Run(context, Array.Empty<string>());

        public void Run(Context context, IReadOnlyCollection<string> labels)
        {
            while (Condition.Resolve(context).AsBool())
            {
                Body.Run(context);
                if (LoopControl.ShouldExit(context, labels)) return;
            }
        }
    }

    internal static class LoopControl
    {
        /// <summary>
        /// Called after each iteration. Consumes a <c>break</c> or <c>continue</c> aimed at this loop (unlabelled, or
        /// naming one of <paramref name="labels"/>), and returns true if the loop should stop: for a <c>break</c>, or for
        /// a <c>return</c> or a jump aimed at an outer statement, which are left pending for the caller.
        /// </summary>
        public static bool ShouldExit(Context context, IReadOnlyCollection<string> labels)
        {
            if (context.Return is not null) return true;
            if (context.Jump == Jump.None) return false;

            bool aimedHere = context.JumpLabel is null || labels.Contains(context.JumpLabel);
            if (!aimedHere) return true;

            Jump jump = context.Jump;
            context.ClearJump();
            return jump == Jump.Break;
        }
    }

    /// <summary><c>while (condition) statement</c>.</summary>
    public class While : WhileLoop, IClosedBlock
    {
        [Nonterminal]
        public While([Literal("while")] Token keyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, IClosedBlock body)
            : base(condition, body) { }
    }

    /// <summary>A <c>while</c> whose body ends in an <c>if</c> with no <c>else</c>.</summary>
    public class OpenWhile : WhileLoop, IOpenBlock
    {
        [Nonterminal]
        public OpenWhile([Literal("while")] Token keyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, IOpenBlock body)
            : base(condition, body) { }
    }

    /// <summary>
    /// <c>do statement while (condition);</c>. The body always runs at least once; <c>continue</c> skips to the
    /// condition check.
    /// </summary>
    /// <remarks>
    /// It ends with <c>;</c>, so it can't swallow a following <c>else</c>, which makes it closed even when its body
    /// is an <c>if</c> with no <c>else</c>.
    /// </remarks>
    public class DoWhile : IClosedBlock, ILabelledLoop
    {
        // "do" must be followed by whitespace or a comment, unless the body is a block: otherwise
        // "dox += 1; while (c);" could also be read as "do x += 1; while (c);".
        [Nonterminal]
        public DoWhile([Literal("do")] Token keyword, [Pattern(typeof(Patterns.Gap))] Token gap, IBlock body, [Literal("while")] Token whileKeyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, [Literal(";")] Token end)
            : this(body, condition) { }

        [Nonterminal]
        public DoWhile([Literal("do")] Token keyword, Block body, [Literal("while")] Token whileKeyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, [Literal(";")] Token end)
            : this(body, condition) { }

        private DoWhile(IBlock body, IResolvable condition)
        {
            Body = body;
            Condition = condition;
        }

        public IBlock Body { get; }
        public IResolvable Condition { get; }

        public void Run(Context context) => Run(context, Array.Empty<string>());

        public void Run(Context context, IReadOnlyCollection<string> labels)
        {
            do
            {
                Body.Run(context);
                if (LoopControl.ShouldExit(context, labels)) return;
            }
            while (Condition.Resolve(context).AsBool());
        }
    }

    public abstract class ForLoop : ILabelledLoop
    {
        protected ForLoop(IResolvable initialiser, IResolvable condition, IResolvable step, IBlock body)
        {
            Initialiser = initialiser;
            Condition = condition;
            Step = step;
            Body = body;
        }

        public IResolvable Initialiser { get; }
        public IResolvable Condition { get; }
        public IResolvable Step { get; }
        public IBlock Body { get; }

        public void Run(Context context) => Run(context, Array.Empty<string>());

        public void Run(Context context, IReadOnlyCollection<string> labels)
        {
            // Variables declared in the initialiser are scoped to the loop.
            Context loopContext = new Context(context);
            for (Initialiser.Resolve(loopContext); Condition.Resolve(loopContext).AsBool(); Step.Resolve(loopContext))
            {
                Body.Run(loopContext);
                if (LoopControl.ShouldExit(loopContext, labels))
                {
                    context.TakeInterruption(loopContext);
                    return;
                }
            }
        }
    }

    /// <summary><c>for (initialiser; condition; step) statement</c>. All three parts are required.</summary>
    public class For : ForLoop, IClosedBlock
    {
        [Nonterminal]
        public For([Literal("for")] Token keyword, [Literal("(")] Token leftBracket, IResolvable initialiser, [Literal(";")] Token separator1, IResolvable condition, [Literal(";")] Token separator2, IResolvable step, [Literal(")")] Token rightBracket, IClosedBlock body)
            : base(initialiser, condition, step, body) { }
    }

    /// <summary>A <c>for</c> whose body ends in an <c>if</c> with no <c>else</c>.</summary>
    public class OpenFor : ForLoop, IOpenBlock
    {
        [Nonterminal]
        public OpenFor([Literal("for")] Token keyword, [Literal("(")] Token leftBracket, IResolvable initialiser, [Literal(";")] Token separator1, IResolvable condition, [Literal(";")] Token separator2, IResolvable step, [Literal(")")] Token rightBracket, IOpenBlock body)
            : base(initialiser, condition, step, body) { }
    }
}

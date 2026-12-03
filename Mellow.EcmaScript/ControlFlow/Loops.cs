using Mellow.Compilers;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.ControlFlow
{
    public abstract class WhileLoop : ILabelledLoop
    {
        protected WhileLoop(IExpression condition, IBlock body)
        {
            Condition = condition;
            Body = body;
        }

        public IExpression Condition { get; }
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
        public While([Keyword("while")] Token keyword, [Literal("(")] Token leftBracket, IExpression condition, [Literal(")")] Token rightBracket, IClosedBlock body)
            : base(condition, body) { }
    }

    /// <summary>A <c>while</c> whose body ends in an <c>if</c> with no <c>else</c>.</summary>
    public class OpenWhile : WhileLoop, IOpenBlock
    {
        [Nonterminal]
        public OpenWhile([Keyword("while")] Token keyword, [Literal("(")] Token leftBracket, IExpression condition, [Literal(")")] Token rightBracket, IOpenBlock body)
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
        [Nonterminal]
        public DoWhile([Keyword("do")] Token keyword, IBlock body, [Keyword("while")] Token whileKeyword, [Literal("(")] Token leftBracket, IExpression condition, [Literal(")")] Token rightBracket, StatementEnd end)
            : this(body, condition) { }

        /// <summary>As in JavaScript, a <c>do</c>/<c>while</c> needs no <c>;</c> or line break after it.</summary>
        [Nonterminal(Cost = 1)]
        public DoWhile([Keyword("do")] Token keyword, IBlock body, [Keyword("while")] Token whileKeyword, [Literal("(")] Token leftBracket, IExpression condition, [Literal(")")] Token rightBracket)
            : this(body, condition) { }

        private DoWhile(IBlock body, IExpression condition)
        {
            Body = body;
            Condition = condition;
        }

        public IBlock Body { get; }
        public IExpression Condition { get; }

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
        protected ForLoop(ForStart start, ForTest test, ForUpdate update, IBlock body)
        {
            Initialiser = start.Initialiser;
            Condition = test.Condition;
            Step = update.Step;
            Body = body;
        }

        /// <summary>A <see cref="VariableDeclaration"/> or an <see cref="IExpression"/>, or <c>null</c> if there's none.</summary>
        public ISourceNode? Initialiser { get; }
        /// <summary>The condition, or <c>null</c> to loop until a <c>break</c> or <c>return</c>.</summary>
        public IExpression? Condition { get; }
        public IExpression? Step { get; }
        public IBlock Body { get; }

        public void Run(Context context) => Run(context, Array.Empty<string>());

        public void Run(Context context, IReadOnlyCollection<string> labels)
        {
            // Variables declared in the initialiser are scoped to the loop.
            Context loopContext = new Context(context);
            string[] perIteration = Array.Empty<string>();
            switch (Initialiser)
            {
                case VariableDeclaration declaration:
                    if (declaration.IsLexical)
                    {
                        perIteration = declaration.Names.ToArray();
                        VariableDeclaration.Hoist(loopContext, perIteration);
                    }
                    declaration.Execute(loopContext);
                    break;
                case IExpression expression:
                    expression.Resolve(loopContext);
                    break;
            }

            // As in JavaScript, each iteration of a let or const loop gets its own copy of the loop's variables, made
            // before the step runs, so a closure created in the body keeps that iteration's values. var's are shared.
            Context iteration = perIteration.Length > 0 ? loopContext.CopyForIteration(perIteration) : loopContext;
            while (Condition is null || Condition.Resolve(iteration).AsBool())
            {
                Body.Run(iteration);
                if (LoopControl.ShouldExit(iteration, labels))
                {
                    context.TakeInterruption(iteration);
                    return;
                }
                if (perIteration.Length > 0) iteration = iteration.CopyForIteration(perIteration);
                Step?.Resolve(iteration);
            }
        }
    }

    /// <summary>The start of a <c>for</c> loop's brackets: <c>(</c>, an optional initialiser, and <c>;</c>.</summary>
    public class ForStart : ISourceNode
    {
        [Nonterminal]
        public ForStart([Literal("(")] Token leftBracket, [Literal(";")] Token separator) { }

        [Nonterminal]
        public ForStart([Literal("(")] Token leftBracket, VariableDeclaration initialiser, [Literal(";")] Token separator)
        {
            Initialiser = initialiser;
        }

        [Nonterminal]
        public ForStart([Literal("(")] Token leftBracket, IExpression initialiser, [Literal(";")] Token separator)
        {
            Initialiser = initialiser;
        }

        public ISourceNode? Initialiser { get; }
    }

    /// <summary>A <c>for</c> loop's optional condition and the <c>;</c> after it.</summary>
    public class ForTest : ISourceNode
    {
        [Nonterminal]
        public ForTest([Literal(";")] Token separator) { }

        [Nonterminal]
        public ForTest(IExpression condition, [Literal(";")] Token separator)
        {
            Condition = condition;
        }

        public IExpression? Condition { get; }
    }

    /// <summary>A <c>for</c> loop's optional step and the closing <c>)</c>.</summary>
    public class ForUpdate : ISourceNode
    {
        [Nonterminal]
        public ForUpdate([Literal(")")] Token rightBracket) { }

        [Nonterminal]
        public ForUpdate(IExpression step, [Literal(")")] Token rightBracket)
        {
            Step = step;
        }

        public IExpression? Step { get; }
    }

    /// <summary>
    /// <c>for (initialiser; condition; step) statement</c>. Each of the three parts can be left out: <c>for (;;)</c>
    /// loops until a <c>break</c> or <c>return</c>.
    /// </summary>
    public class For : ForLoop, IClosedBlock
    {
        [Nonterminal]
        public For([Keyword("for")] Token keyword, ForStart start, ForTest test, ForUpdate update, IClosedBlock body)
            : base(start, test, update, body) { }
    }

    /// <summary>A <c>for</c> whose body ends in an <c>if</c> with no <c>else</c>.</summary>
    public class OpenFor : ForLoop, IOpenBlock
    {
        [Nonterminal]
        public OpenFor([Keyword("for")] Token keyword, ForStart start, ForTest test, ForUpdate update, IOpenBlock body)
            : base(start, test, update, body) { }
    }
}
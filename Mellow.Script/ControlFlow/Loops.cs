using Mellow.Compilers;
using Mellow.Script.Operators;
using Mellow.Script.Values;

namespace Mellow.Script.ControlFlow
{
    public abstract class WhileLoop
    {
        protected WhileLoop(IResolvable condition, IBlock body)
        {
            Condition = condition;
            Body = body;
        }

        public IResolvable Condition { get; }
        public IBlock Body { get; }

        public void Run(Context context)
        {
            while (Condition.Resolve(context).AsBool())
            {
                Body.Run(context);
                if (context.Return is not null) return;
            }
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

    public abstract class ForLoop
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

        public void Run(Context context)
        {
            // Variables declared in the initialiser are scoped to the loop.
            Context loopContext = new Context(context);
            for (Initialiser.Resolve(loopContext); Condition.Resolve(loopContext).AsBool(); Step.Resolve(loopContext))
            {
                Body.Run(loopContext);
                if (loopContext.Return is not null)
                {
                    context.Return = loopContext.Return;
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

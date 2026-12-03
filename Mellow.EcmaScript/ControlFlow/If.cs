using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.ControlFlow
{
    public abstract class Conditional
    {
        protected Conditional(IExpression condition, IBlock then, IBlock? otherwise)
        {
            Condition = condition;
            Then = then;
            Otherwise = otherwise;
        }

        public IExpression Condition { get; }
        public IBlock Then { get; }
        public IBlock? Otherwise { get; }

        public void Run(Context context)
        {
            if (Condition.Resolve(context).AsBool())
                Then.Run(context);
            else
                Otherwise?.Run(context);
        }
    }

    /// <summary><c>if (condition) statement</c> with no <c>else</c>.</summary>
    public class If : Conditional, IOpenBlock
    {
        [Nonterminal]
        public If([Keyword("if")] Token keyword, [Literal("(")] Token leftBracket, IExpression condition, [Literal(")")] Token rightBracket, IBlock then)
            : base(condition, then, null) { }
    }

    /// <summary><c>if (condition) statement else statement</c>, where neither branch ends in an unmatched <c>if</c>.</summary>
    public class IfElse : Conditional, IClosedBlock
    {
        [Nonterminal]
        public IfElse([Keyword("if")] Token keyword, [Literal("(")] Token leftBracket, IExpression condition, [Literal(")")] Token rightBracket, IClosedBlock then, [Keyword("else")] Token elseKeyword, IClosedBlock otherwise)
            : base(condition, then, otherwise) { }
    }

    /// <summary><c>if (a) x; else if (b) y;</c>: an <c>if</c>/<c>else</c> whose <c>else</c> branch is itself open.</summary>
    public class OpenIfElse : Conditional, IOpenBlock
    {
        [Nonterminal]
        public OpenIfElse([Keyword("if")] Token keyword, [Literal("(")] Token leftBracket, IExpression condition, [Literal(")")] Token rightBracket, IClosedBlock then, [Keyword("else")] Token elseKeyword, IOpenBlock otherwise)
            : base(condition, then, otherwise) { }
    }
}

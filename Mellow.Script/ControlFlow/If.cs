using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Operators;
using Mellow.Script.Values;

namespace Mellow.Script.ControlFlow
{
    public abstract class Conditional
    {
        protected Conditional(IResolvable condition, IBlock then, IBlock? otherwise)
        {
            Condition = condition;
            Then = then;
            Otherwise = otherwise;
        }

        public IResolvable Condition { get; }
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
        public If([Literal("if")] Token keyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, IBlock then)
            : base(condition, then, null) { }
    }

    /// <summary><c>if (condition) statement else statement</c>, where neither branch ends in an unmatched <c>if</c>.</summary>
    public class IfElse : Conditional, IClosedBlock
    {
        // "else" must be followed by whitespace or a comment, unless the branch is a block: "elsewhere = 1;" isn't "else where = 1;".
        [Nonterminal]
        public IfElse([Literal("if")] Token keyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, IClosedBlock then, [Literal("else")] Token elseKeyword, [Pattern(typeof(Patterns.Gap))] Token gap, IClosedBlock otherwise)
            : base(condition, then, otherwise) { }

        [Nonterminal]
        public IfElse([Literal("if")] Token keyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, IClosedBlock then, [Literal("else")] Token elseKeyword, Block otherwise)
            : base(condition, then, otherwise) { }
    }

    /// <summary><c>if (a) x; else if (b) y;</c>: an <c>if</c>/<c>else</c> whose <c>else</c> branch is itself open.</summary>
    public class OpenIfElse : Conditional, IOpenBlock
    {
        [Nonterminal]
        public OpenIfElse([Literal("if")] Token keyword, [Literal("(")] Token leftBracket, IResolvable condition, [Literal(")")] Token rightBracket, IClosedBlock then, [Literal("else")] Token elseKeyword, [Pattern(typeof(Patterns.Gap))] Token gap, IOpenBlock otherwise)
            : base(condition, then, otherwise) { }
    }
}

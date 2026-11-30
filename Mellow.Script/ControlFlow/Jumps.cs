using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    public enum Jump
    {
        None,
        Break,
        Continue,
    }
}

namespace Mellow.Script.ControlFlow
{
    /// <summary><c>break</c> leaves the innermost loop or switch; <c>break label</c> leaves the statement with that label.</summary>
    public class Break : IExecutable
    {
        [Nonterminal]
        public Break([Literal("break")] Token keyword)
        {
            Keyword = keyword;
        }

        // Whitespace or a comment before the label is required, so "breakout;" isn't read as "break out;".
        [Nonterminal]
        public Break([Literal("break")] Token keyword, [Pattern(typeof(Patterns.Gap))] Token gap, Token<Patterns.Identifier> label)
        {
            Keyword = keyword;
            Label = label.Value;
        }

        public Token Keyword { get; }
        public string? Label { get; }

        public void Execute(Context context) => context.SetJump(Jump.Break, Label);
    }

    /// <summary><c>continue</c> skips to the next iteration of the innermost loop; <c>continue label</c>, of the loop with that label.</summary>
    public class Continue : IExecutable
    {
        [Nonterminal]
        public Continue([Literal("continue")] Token keyword)
        {
            Keyword = keyword;
        }

        [Nonterminal]
        public Continue([Literal("continue")] Token keyword, [Pattern(typeof(Patterns.Gap))] Token gap, Token<Patterns.Identifier> label)
        {
            Keyword = keyword;
            Label = label.Value;
        }

        public Token Keyword { get; }
        public string? Label { get; }

        public void Execute(Context context) => context.SetJump(Jump.Continue, Label);
    }

    /// <summary>A loop that can be told the labels attached to it, so it can consume jumps aimed at those labels.</summary>
    internal interface ILabelledLoop
    {
        void Run(Context context, IReadOnlyCollection<string> labels);
    }

    /// <summary>
    /// <c>label: statement</c>. <c>break label</c> inside the statement leaves it; if the statement is a loop,
    /// <c>continue label</c> continues it.
    /// </summary>
    public abstract class LabelledStatement
    {
        protected LabelledStatement(Token<Patterns.Identifier> label, IBlock body)
        {
            Label = label.Value;
            Body = body;
        }

        public string Label { get; }
        public IBlock Body { get; }

        public void Run(Context context) => Run(context, Array.Empty<string>());

        // Labels can be stacked ("a: b: while (...)"); the loop gets all of them.
        private void Run(Context context, IReadOnlyCollection<string> outerLabels)
        {
            string[] labels = outerLabels.Append(Label).ToArray();

            switch (Body)
            {
                case LabelledStatement inner: inner.Run(context, labels); break;
                case ILabelledLoop loop: loop.Run(context, labels); break;
                default: Body.Run(context); break;
            }

            if (context.Jump == Jump.None || context.JumpLabel != Label) return;

            // A loop consumes "continue label" itself, so one that gets here labels something that isn't a loop.
            if (context.Jump == Jump.Continue)
                throw new Exception($"'continue {Label}' must refer to a loop");

            context.ClearJump();
        }
    }

    /// <summary>A labelled statement that can't swallow a following <c>else</c> (see <see cref="IClosedBlock"/>).</summary>
    public class Labelled : LabelledStatement, IClosedBlock
    {
        [Nonterminal]
        public Labelled(Token<Patterns.Identifier> label, [Literal(":")] Token colon, IClosedBlock body) : base(label, body) { }
    }

    /// <summary>A labelled statement ending in an <c>if</c> with no <c>else</c>.</summary>
    public class OpenLabelled : LabelledStatement, IOpenBlock
    {
        [Nonterminal]
        public OpenLabelled(Token<Patterns.Identifier> label, [Literal(":")] Token colon, IOpenBlock body) : base(label, body) { }
    }
}

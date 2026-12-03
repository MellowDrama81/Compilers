using Mellow.Compilers;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.ControlFlow
{
    /// <summary>
    /// <c>switch (value) { case 1: ... break; case 2: case 3: ... default: ... }</c>, with JavaScript's semantics.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>The value is evaluated once. Case expressions are evaluated in order until one strictly equals it
    /// (<c>===</c>, so <c>1</c> matches <c>1.0</c> but not <c>"1"</c>). If none does, execution starts at <c>default</c>,
    /// wherever it appears.</item>
    /// <item>Execution falls through into later clauses until a <c>break</c>, which leaves the switch.
    /// <c>continue</c> and <c>return</c> pass through to the enclosing loop or function.</item>
    /// <item>The whole body is one scope.</item>
    /// </list>
    /// </remarks>
    public class Switch : IClosedBlock
    {
        [Nonterminal]
        public Switch([Keyword("switch")] Token keyword, [Literal("(")] Token leftBracket, IExpression value, [Literal(")")] Token rightBracket, [Literal("{")] Token leftBrace, IEnumerable<SwitchClause> clauses, [Literal("}")] Token rightBrace)
        {
            Value = value;
            Clauses = clauses.ToArray();
        }

        [Nonterminal]
        public Switch([Keyword("switch")] Token keyword, [Literal("(")] Token leftBracket, IExpression value, [Literal(")")] Token rightBracket, [Literal("{")] Token leftBrace, [Literal("}")] Token rightBrace)
        {
            Value = value;
            Clauses = Array.Empty<SwitchClause>();
        }

        public IExpression Value { get; }
        public IReadOnlyList<SwitchClause> Clauses { get; }

        /// <summary>The <c>let</c> and <c>const</c> names declared directly in the clauses, worked out on first use.</summary>
        private string[]? lexicalNames;

        internal string[] LexicalNames => lexicalNames ??= VariableDeclaration.LexicalNames(Clauses.SelectMany(clause => clause.Statements));

        public void Run(Context context)
        {
            // Checked when run rather than when parsed: constructors also run on partial parses, so they shouldn't throw.
            if (Clauses.Count(clause => clause.IsDefault) > 1)
                throw new Exception("A switch can't have more than one default clause");

            Context scope = new Context(context);
            IValue value = Value.Resolve(scope);

            // The clauses share one scope, so their let and const names are hoisted together, as in a block. The value
            // was worked out first, outside their temporal dead zone.
            VariableDeclaration.Hoist(scope, LexicalNames);

            int start = FindStart(scope, value);
            if (start < 0) return;

            for (int i = start; i < Clauses.Count; i++)
            {
                foreach (IBlock statement in Clauses[i].Statements)
                {
                    statement.Run(scope);
                    if (!scope.Interrupted) continue;

                    // An unlabelled break is aimed at this switch. Anything else (return, continue, or a labelled
                    // break, even one naming this switch's own label) belongs to an outer statement.
                    if (scope.Jump == Jump.Break && scope.JumpLabel is null && scope.Return is null)
                        return;

                    context.TakeInterruption(scope);
                    return;
                }
            }
        }

        private int FindStart(Context scope, IValue value)
        {
            for (int i = 0; i < Clauses.Count; i++)
            {
                // As in JavaScript, cases compare strictly (===): case "1" doesn't match 1.
                if (Clauses[i].Test is IExpression test && Operations.StrictlyEquals(value, test.Resolve(scope)))
                    return i;
            }

            for (int i = 0; i < Clauses.Count; i++)
            {
                if (Clauses[i].IsDefault) return i;
            }

            return -1;
        }
    }

    /// <summary>One <c>case value:</c> or <c>default:</c> clause, with the statements that follow it (possibly none).</summary>
    public class SwitchClause : ISourceNode
    {
        [Nonterminal]
        public SwitchClause([Keyword("case")] Token keyword, IExpression test, [Literal(":")] Token colon, IEnumerable<IBlock> statements)
        {
            Test = test;
            Statements = statements.ToArray();
        }

        [Nonterminal]
        public SwitchClause([Keyword("case")] Token keyword, IExpression test, [Literal(":")] Token colon)
        {
            Test = test;
            Statements = Array.Empty<IBlock>();
        }

        [Nonterminal]
        public SwitchClause([Keyword("default")] Token keyword, [Literal(":")] Token colon, IEnumerable<IBlock> statements)
        {
            Statements = statements.ToArray();
        }

        [Nonterminal]
        public SwitchClause([Keyword("default")] Token keyword, [Literal(":")] Token colon)
        {
            Statements = Array.Empty<IBlock>();
        }

        /// <summary>The value to compare against, or null for <c>default</c>.</summary>
        public IExpression? Test { get; }
        public bool IsDefault => Test is null;
        public IReadOnlyList<IBlock> Statements { get; }
    }
}

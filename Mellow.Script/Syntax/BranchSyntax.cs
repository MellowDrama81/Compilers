using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal interface IBreakTargetSyntax : IControlSyntax;
internal interface IIterationSyntax : IBreakTargetSyntax;

internal sealed class JumpStatementSyntax : IScriptStatementSyntax, IModuleItemSyntax
{
    [Nonterminal]
    public JumpStatementSyntax([Terminal("jump-keyword")] Token keyword, [Terminal("semicolon")] Token end)
        => Keyword = keyword;

    [Nonterminal]
    public JumpStatementSyntax([Terminal("jump-keyword")] Token keyword, [Terminal("no-line-break")] Token sameLine,
        [Terminal("identifier")] Token label, [Terminal("semicolon")] Token end)
    {
        Keyword = keyword;
        Label = label;
    }

    public Token Keyword { get; }
    public Token? Label { get; }
}

internal abstract class LabelledSyntax(Token label, object statement) : IControlSyntax
{
    public Token Label { get; } = label;
    public object Statement { get; } = statement;
}

internal sealed class LabelledSyntax<TStatement> : LabelledSyntax where TStatement : class
{
    [Nonterminal]
    public LabelledSyntax([Terminal("identifier")] Token label, [Terminal(":")] Token colon,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)]
        TStatement statement) : base(label, statement)
    {
        EmbeddedStatement.Require(statement, allowFunction: (label.Flags & TokenFlags.StrictContext) == 0,
            allowLabelledFunction: true);
    }
}

internal sealed class SwitchSyntax<TStatement> : IBreakTargetSyntax where TStatement : class
{
    [Nonterminal]
    public SwitchSyntax([Terminal("switch")] Token keyword, [Terminal("(")] Token open,
        IExpressionSyntax value, [Terminal(")")] Token close, [Terminal("{")] Token brace,
        SwitchClausesSyntax<TStatement> clauses, [Terminal("}")] Token end)
    {
        Value = value;
        List<SwitchClauseSyntax<TStatement>> entries = new();
        for (var node = clauses; node?.Last is { } clause; node = node.Previous) entries.Add(clause);
        entries.Reverse();
        bool hasDefault = false;
        foreach (var clause in entries)
        {
            if (clause.Test is not null) continue;
            if (hasDefault)
                throw new EarlySyntaxError("Duplicate default clause", clause.Keyword.Start, clause.Keyword.End);
            hasDefault = true;
        }
        Clauses = entries.ToArray();
        DeclarationValidation.Validate(Clauses.SelectMany(clause => clause.Statements.ToArray()),
            functionsAreLexical: true, allowDuplicateFunctions: (keyword.Flags & TokenFlags.StrictContext) == 0);
    }

    public IExpressionSyntax Value { get; }
    public IReadOnlyList<SwitchClauseSyntax<TStatement>> Clauses { get; }
}

internal sealed class SwitchClausesSyntax<TStatement> where TStatement : class
{
    [Nonterminal]
    public SwitchClausesSyntax() { }

    [Nonterminal]
    public SwitchClausesSyntax(SwitchClausesSyntax<TStatement> previous, SwitchClauseSyntax<TStatement> last)
    {
        Previous = previous;
        Last = last;
    }

    public SwitchClausesSyntax<TStatement>? Previous { get; }
    public SwitchClauseSyntax<TStatement>? Last { get; }
}

internal sealed class SwitchClauseSyntax<TStatement> where TStatement : class
{
    [Nonterminal]
    public SwitchClauseSyntax([Terminal("case")] Token keyword, IExpressionSyntax test, [Terminal(":")] Token colon,
        StatementListSyntax<TStatement> statements) : this(keyword, statements) => Test = test;

    [Nonterminal]
    public SwitchClauseSyntax([Terminal("default")] Token keyword, [Terminal(":")] Token colon,
        StatementListSyntax<TStatement> statements) : this(keyword, statements) { }

    private SwitchClauseSyntax(Token keyword, StatementListSyntax<TStatement> statements)
    {
        Keyword = keyword;
        Statements = statements;
    }

    public Token Keyword { get; }
    public IExpressionSyntax? Test { get; }
    public StatementListSyntax<TStatement> Statements { get; }
}

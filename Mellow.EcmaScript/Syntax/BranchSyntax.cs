using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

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

internal sealed class LabelledSyntax<TStatement> : LabelledSyntax, IStrictValidatedSyntax where TStatement : class
{
    [Nonterminal]
    public LabelledSyntax([Terminal("identifier")] Token label, [Terminal(":")] Token colon,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)]
        TStatement statement) : base(label, statement)
    {
        EmbeddedStatement.Require(statement, allowFunction: (label.Flags & TokenFlags.StrictContext) == 0,
            allowLabelledFunction: true);
    }

    public void ValidateStrict() => EmbeddedStatement.Require(Statement, allowLabelledFunction: true);
}

internal sealed class SwitchSyntax<TStatement> : IBreakTargetSyntax, IStrictValidatedSyntax where TStatement : class
{
    [Nonterminal]
    public SwitchSyntax([Terminal("switch")] Token keyword, [Terminal("(")] Token open,
        IExpressionSyntax value, [Terminal(")")] Token close, [Terminal("{")] Token brace,
        RepeatedTokens<SwitchClauseSyntax<TStatement>> clauses, [Terminal("}")] Token end)
    {
        Value = value;
        Clauses = clauses.ToArray();
        bool hasDefault = false;
        foreach (var clause in Clauses)
        {
            if (clause.Test is not null) continue;
            if (hasDefault)
                throw new EarlySyntaxError("Duplicate default clause", clause.Keyword.Start, clause.Keyword.End);
            hasDefault = true;
        }
        parsedStrict = (keyword.Flags & TokenFlags.StrictContext) != 0;
        DeclarationValidation.Validate(Clauses.SelectMany(clause => clause.Statements.ToArray()),
            functionsAreLexical: true, allowDuplicateFunctions: !parsedStrict);
    }

    private readonly bool parsedStrict;

    public void ValidateStrict()
    {
        if (!parsedStrict)
            DeclarationValidation.Validate(Clauses.SelectMany(clause => clause.Statements.ToArray()),
                functionsAreLexical: true, allowDuplicateFunctions: false);
    }

    public IExpressionSyntax Value { get; }
    public IReadOnlyList<SwitchClauseSyntax<TStatement>> Clauses { get; }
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

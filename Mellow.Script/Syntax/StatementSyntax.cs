using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal interface IStatementSyntax;
internal interface IScriptStatementSyntax : IStatementSyntax;
internal interface IModuleItemSyntax;
internal interface IModuleDeclarationSyntax : IModuleItemSyntax
{
    IEnumerable<Token> BoundNames { get; }
}

internal interface IDefaultExportDeclarationSyntax
{
    Token? Name { get; }
}

internal sealed class StatementListSyntax<TStatement> where TStatement : class
{
    [Nonterminal]
    public StatementListSyntax() { }

    [Nonterminal]
    public StatementListSyntax(StatementListSyntax<TStatement> previous,
        [GrammarContext(Disable = (int)GrammarFlags.EmbeddedStatement)] TStatement statement)
    {
        Previous = previous;
        Last = statement;
    }

    public StatementListSyntax<TStatement>? Previous { get; }
    public TStatement? Last { get; }

    public TStatement[] ToArray()
    {
        List<TStatement> statements = new();
        for (StatementListSyntax<TStatement>? node = this; node?.Last is TStatement statement; node = node.Previous)
            statements.Add(statement);
        statements.Reverse();
        return statements.ToArray();
    }
}

internal sealed class ExpressionStatementSyntax : IScriptStatementSyntax, IModuleItemSyntax
{
    [Nonterminal]
    public ExpressionStatementSyntax([Terminal("expression-statement-start")] Token start,
        IExpressionSyntax expression, [Terminal("semicolon")] Token end) =>
        Expression = expression;

    public IExpressionSyntax Expression { get; }
}

internal sealed class FunctionDeclarationSyntax : IScriptStatementSyntax, IModuleDeclarationSyntax
{
    [Nonterminal]
    public FunctionDeclarationSyntax([Terminal("function")] Token keyword, [Terminal("identifier")] Token name,
        [Terminal("(")] Token parametersOpen,
        [GrammarContext(Enable = (int)GrammarFlags.NewTarget, Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token parametersClose,
        [GrammarContext(Enable = (int)GrammarFlags.NewTarget, Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
    {
        Name = name;
        Parameters = parameters;
        FunctionBody = body;
        SyntaxDirectives.ValidateFunction(keyword, name, parameters, body.Statements);
    }

    public Token Name { get; }
    public IEnumerable<Token> BoundNames => [Name];
    public FormalParametersSyntax Parameters { get; }
    public FunctionBodySyntax FunctionBody { get; }
    public StatementListSyntax<IStatementSyntax> Body => FunctionBody.Statements;
}

internal sealed class ReturnStatementSyntax : IStatementSyntax
{
    [Nonterminal]
    public ReturnStatementSyntax([Terminal("return")] Token keyword, [Terminal("semicolon")] Token end) { }

    [Nonterminal]
    public ReturnStatementSyntax([Terminal("return")] Token keyword, [Terminal("no-line-break")] Token sameLine,
        IExpressionSyntax expression, [Terminal("semicolon")] Token end) => Expression = expression;

    public IExpressionSyntax? Expression { get; }
}

internal sealed class EmptyStatementSyntax : IScriptStatementSyntax, IModuleItemSyntax
{
    [Nonterminal]
    public EmptyStatementSyntax([Terminal(";")] Token semicolon) => Semicolon = semicolon;

    public Token Semicolon { get; }
}

internal sealed class DebuggerStatementSyntax : IScriptStatementSyntax, IModuleItemSyntax
{
    [Nonterminal]
    public DebuggerStatementSyntax([Terminal("debugger")] Token keyword, [Terminal("semicolon")] Token end)
        => Keyword = keyword;

    public Token Keyword { get; }
}

internal sealed class ThrowStatementSyntax : IScriptStatementSyntax, IModuleItemSyntax
{
    [Nonterminal]
    public ThrowStatementSyntax([Terminal("throw")] Token keyword, [Terminal("no-line-break")] Token sameLine,
        IExpressionSyntax expression, [Terminal("semicolon")] Token end) => Expression = expression;

    public IExpressionSyntax Expression { get; }
}

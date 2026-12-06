using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal sealed class FunctionBodySyntax
{
    [Nonterminal]
    public FunctionBodySyntax([Terminal("{")] Token open, StatementListSyntax<IStatementSyntax> statements,
        [Terminal("}")] Token close)
    {
        Start = open.Start;
        End = close.End;
        Statements = statements;
    }

    public int Start { get; }
    public int End { get; }
    public StatementListSyntax<IStatementSyntax> Statements { get; }
}

internal sealed class FunctionExpressionSyntax : IMemberExpressionSyntax, IDefaultExportDeclarationSyntax, IStrictValidatedSyntax
{
    [Nonterminal]
    public FunctionExpressionSyntax([Terminal("function")] Token keyword, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)GrammarFlags.NewTarget, Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.NewTarget, Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : this(keyword, null, parameters, body) { }

    [Nonterminal]
    public FunctionExpressionSyntax([Terminal("function")] Token keyword,
        [GrammarContext(Disable = (int)GrammarFlags.FunctionOperators)] [Terminal("identifier")] Token name,
        [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)GrammarFlags.NewTarget, Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.NewTarget, Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body) : this(keyword, name, parameters, body) { }

    private FunctionExpressionSyntax(Token keyword, Token? name, FormalParametersSyntax parameters, FunctionBodySyntax body)
    {
        Start = keyword.Start;
        Name = name;
        Parameters = parameters;
        FunctionBody = body;
        SyntaxDirectives.ValidateFunction(keyword, name, parameters, body.Statements);
    }

    public int Start { get; }
    public int End => FunctionBody.End;
    public Token? Name { get; }
    public FormalParametersSyntax Parameters { get; }
    public FunctionBodySyntax FunctionBody { get; }

    // A nested function inherits strictness from an enclosing function's directive after its own tokens were read.
    public void ValidateStrict()
    {
        if (Name is Token name) SyntaxDirectives.RequireStrictBinding(name);
        SyntaxDirectives.ValidateParameters(Parameters, null, strict: true);
    }
}

internal sealed class ArrowSyntax : IAssignmentSyntax
{
    private const int ParameterOperators = (int)(GrammarFlags.YieldExpression | GrammarFlags.AwaitExpression);
    private const int BodyOperators = (int)GrammarFlags.FunctionOperators;
    private const int AsyncBody = (int)(GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression);

    [Nonterminal]
    public ArrowSyntax([GrammarContext(Disable = ParameterOperators)]
        ArrowParametersSyntax parameters, [Terminal("no-line-break")] Token sameLine, [Terminal("=>")] Token arrow,
        [GrammarContext(Disable = BodyOperators)] FunctionBodySyntax body)
        : this(null, parameters, arrow, body, null) { }

    [Nonterminal]
    public ArrowSyntax([GrammarContext(Disable = ParameterOperators)]
        ArrowParametersSyntax parameters, [Terminal("no-line-break")] Token sameLine,
        [Terminal("=>")] Token arrow, [Terminal("arrow-expression-start")] Token start,
        [GrammarContext(Disable = BodyOperators)] IAssignmentSyntax expression)
        : this(null, parameters, arrow, null, expression) { }

    [Nonterminal]
    public ArrowSyntax([Terminal("async")] Token asyncKeyword, [Terminal("no-line-break")] Token sameLine,
        [GrammarContext(Enable = (int)GrammarFlags.AwaitReserved, Disable = ParameterOperators)]
        ArrowParametersSyntax parameters, [Terminal("no-line-break")] Token sameArrowLine,
        [Terminal("=>")] Token arrow,
        [GrammarContext(Enable = AsyncBody, Disable = BodyOperators)] FunctionBodySyntax body)
        : this(asyncKeyword, parameters, arrow, body, null) { }

    [Nonterminal]
    public ArrowSyntax([Terminal("async")] Token asyncKeyword, [Terminal("no-line-break")] Token sameLine,
        [GrammarContext(Enable = (int)GrammarFlags.AwaitReserved, Disable = ParameterOperators)]
        ArrowParametersSyntax parameters, [Terminal("no-line-break")] Token sameArrowLine,
        [Terminal("=>")] Token arrow, [Terminal("arrow-expression-start")] Token start,
        [GrammarContext(Enable = AsyncBody, Disable = BodyOperators)] IAssignmentSyntax expression)
        : this(asyncKeyword, parameters, arrow, null, expression) { }

    private ArrowSyntax(Token? asyncKeyword, ArrowParametersSyntax parameters, Token arrow, FunctionBodySyntax? body,
        IAssignmentSyntax? expression)
    {
        AsyncKeyword = asyncKeyword;
        Parameters = parameters;
        Body = body;
        Expression = expression;
        if (body is not null)
            SyntaxDirectives.ValidateFunction(arrow, null, parameters.Parameters, body.Statements, unique: true);
        else
            SyntaxDirectives.ValidateParameters(parameters.Parameters, strictDirective: null,
                strict: (arrow.Flags & TokenFlags.StrictContext) != 0, unique: true);
    }

    public Token? AsyncKeyword { get; }
    public ArrowParametersSyntax Parameters { get; }
    public FunctionBodySyntax? Body { get; }
    public IAssignmentSyntax? Expression { get; }
    public int Start => AsyncKeyword?.Start ?? Parameters.Start;
    public int End => Body?.End ?? Expression!.End;
}

internal sealed class ArrowParametersSyntax
{
    [Nonterminal]
    public ArrowParametersSyntax(IdentifierSyntax identifier)
    {
        Start = identifier.Start;
        Parameters = new FormalParametersSyntax(new SeparatedTokens<ParameterSyntax, CommaSyntax>(new ParameterSyntax(new BindingSyntax(identifier))));
    }

    [Nonterminal]
    public ArrowParametersSyntax([Terminal("(")] Token open, FormalParametersSyntax parameters, [Terminal(")")] Token close)
    {
        Start = open.Start;
        Parameters = parameters;
    }

    public int Start { get; }
    public FormalParametersSyntax Parameters { get; }
}

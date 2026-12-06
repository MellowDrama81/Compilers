using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

public enum FunctionFlavor { Ordinary, Generator, Async, AsyncGenerator }

internal abstract class SpecialFunctionSyntax : IStrictValidatedSyntax
{
    protected SpecialFunctionSyntax(Token start, Token? name, FormalParametersSyntax parameters, FunctionBodySyntax body,
        FunctionFlavor flavor)
    {
        Start = start.Start;
        Name = name;
        Parameters = parameters;
        FunctionBody = body;
        Flavor = flavor;
        SyntaxDirectives.ValidateFunction(start, name, parameters, body.Statements);
    }

    public int Start { get; }
    public int End => FunctionBody.End;
    public Token? Name { get; }
    public IEnumerable<Token> BoundNames => Name is Token name ? [name] : [];
    public FormalParametersSyntax Parameters { get; }
    public FunctionBodySyntax FunctionBody { get; }
    public FunctionFlavor Flavor { get; }

    // A nested function inherits strictness from an enclosing function's directive after its own tokens were read.
    public void ValidateStrict()
    {
        if (Name is Token name) SyntaxDirectives.RequireStrictBinding(name);
        SyntaxDirectives.ValidateParameters(Parameters, null, strict: true);
    }
}

internal sealed class GeneratorFunctionDeclarationSyntax : SpecialFunctionSyntax, IScriptStatementSyntax, IModuleDeclarationSyntax
{
    [Nonterminal]
    public GeneratorFunctionDeclarationSyntax([Terminal("function")] Token start, [Terminal("*")] Token star,
        [Terminal("identifier")] Token name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.YieldExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, name, parameters, body, FunctionFlavor.Generator) { }
}

internal sealed class GeneratorFunctionExpressionSyntax : SpecialFunctionSyntax, IMemberExpressionSyntax, IDefaultExportDeclarationSyntax
{
    [Nonterminal]
    public GeneratorFunctionExpressionSyntax([Terminal("function")] Token start, [Terminal("*")] Token star, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.YieldExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, null, parameters, body, FunctionFlavor.Generator) { }

    [Nonterminal]
    public GeneratorFunctionExpressionSyntax([Terminal("function")] Token start, [Terminal("*")] Token star,
        [GrammarContext(Enable = (int)GrammarFlags.YieldReserved, Disable = (int)GrammarFlags.FunctionOperators)]
        [Terminal("identifier")] Token name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.YieldExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, name, parameters, body, FunctionFlavor.Generator) { }
}

internal sealed class AsyncFunctionDeclarationSyntax : SpecialFunctionSyntax, IScriptStatementSyntax, IModuleDeclarationSyntax
{
    [Nonterminal]
    public AsyncFunctionDeclarationSyntax([Terminal("async")] Token start, [Terminal("no-line-break")] Token sameLine,
        [Terminal("function")] Token keyword,
        [Terminal("identifier")] Token name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.AwaitReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, name, parameters, body, FunctionFlavor.Async) { }
}

internal sealed class AsyncFunctionExpressionSyntax : SpecialFunctionSyntax, IMemberExpressionSyntax, IDefaultExportDeclarationSyntax
{
    [Nonterminal]
    public AsyncFunctionExpressionSyntax([Terminal("async")] Token start, [Terminal("no-line-break")] Token sameLine,
        [Terminal("function")] Token keyword, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.AwaitReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, null, parameters, body, FunctionFlavor.Async) { }

    [Nonterminal]
    public AsyncFunctionExpressionSyntax([Terminal("async")] Token start, [Terminal("no-line-break")] Token sameLine,
        [Terminal("function")] Token keyword,
        [GrammarContext(Enable = (int)GrammarFlags.AwaitReserved, Disable = (int)GrammarFlags.FunctionOperators)]
        [Terminal("identifier")] Token name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.AwaitReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, name, parameters, body, FunctionFlavor.Async) { }
}

internal sealed class AsyncGeneratorFunctionDeclarationSyntax : SpecialFunctionSyntax, IScriptStatementSyntax, IModuleDeclarationSyntax
{
    [Nonterminal]
    public AsyncGeneratorFunctionDeclarationSyntax([Terminal("async")] Token start, [Terminal("no-line-break")] Token sameLine,
        [Terminal("function")] Token keyword, [Terminal("*")] Token star,
        [Terminal("identifier")] Token name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.AwaitReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.AwaitReserved | GrammarFlags.YieldExpression | GrammarFlags.AwaitExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, name, parameters, body, FunctionFlavor.AsyncGenerator) { }
}

internal sealed class AsyncGeneratorFunctionExpressionSyntax : SpecialFunctionSyntax, IMemberExpressionSyntax, IDefaultExportDeclarationSyntax
{
    [Nonterminal]
    public AsyncGeneratorFunctionExpressionSyntax([Terminal("async")] Token start, [Terminal("no-line-break")] Token sameLine,
        [Terminal("function")] Token keyword, [Terminal("*")] Token star, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.AwaitReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.AwaitReserved | GrammarFlags.YieldExpression | GrammarFlags.AwaitExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, null, parameters, body, FunctionFlavor.AsyncGenerator) { }

    [Nonterminal]
    public AsyncGeneratorFunctionExpressionSyntax([Terminal("async")] Token start, [Terminal("no-line-break")] Token sameLine,
        [Terminal("function")] Token keyword, [Terminal("*")] Token star,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.AwaitReserved))]
        [Terminal("identifier")] Token name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.AwaitReserved | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.YieldReserved | GrammarFlags.AwaitReserved | GrammarFlags.YieldExpression | GrammarFlags.AwaitExpression | GrammarFlags.NewTarget),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : base(start, name, parameters, body, FunctionFlavor.AsyncGenerator) { }
}

internal sealed class YieldSyntax : IAssignmentSyntax
{
    [Nonterminal]
    public YieldSyntax([Terminal("yield-keyword")] Token keyword) : this(keyword, null, delegated: false) { }

    [Nonterminal]
    public YieldSyntax([Terminal("yield-keyword")] Token keyword, [Terminal("no-line-break")] Token sameLine,
        IAssignmentSyntax value) : this(keyword, value, delegated: false) { }

    [Nonterminal]
    public YieldSyntax([Terminal("yield-keyword")] Token keyword, [Terminal("no-line-break")] Token sameLine,
        [Terminal("*")] Token star, IAssignmentSyntax value) : this(keyword, value, delegated: true) { }

    private YieldSyntax(Token keyword, IAssignmentSyntax? value, bool delegated)
    {
        Start = keyword.Start;
        End = value?.End ?? keyword.End;
        Value = value;
        Delegated = delegated;
    }

    public int Start { get; }
    public int End { get; }
    public IAssignmentSyntax? Value { get; }
    public bool Delegated { get; }
}

internal sealed class AwaitSyntax : IUnarySyntax
{
    [Nonterminal]
    public AwaitSyntax([Terminal("await-keyword")] Token keyword, IUnarySyntax expression)
    {
        Start = keyword.Start;
        Expression = expression;
    }

    public int Start { get; }
    public int End => Expression.End;
    public IUnarySyntax Expression { get; }
}

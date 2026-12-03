using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal sealed class ResumableMethodSyntax<TName> where TName : class
{
    private const int MethodReferences = (int)(GrammarFlags.NewTarget | GrammarFlags.SuperProperty);
    private const int ResetFunctionContext = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences);
    private const int Generator = (int)GrammarFlags.YieldReserved;
    private const int Async = (int)GrammarFlags.AwaitReserved;

    [Nonterminal]
    public ResumableMethodSyntax([Terminal("*")] Token star, TName name, [Terminal("(")] Token open,
        [GrammarContext(Enable = MethodReferences | Generator, Disable = ResetFunctionContext)]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = MethodReferences | Generator | (int)GrammarFlags.YieldExpression, Disable = ResetFunctionContext)]
        FunctionBodySyntax body) : this(star, name, parameters, body, FunctionFlavor.Generator) { }

    [Nonterminal]
    public ResumableMethodSyntax([Terminal("async")] Token asyncKeyword, [Terminal("no-line-break")] Token sameLine,
        TName name, [Terminal("(")] Token open,
        [GrammarContext(Enable = MethodReferences | Async, Disable = ResetFunctionContext)]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = MethodReferences | Async | (int)GrammarFlags.AwaitExpression, Disable = ResetFunctionContext)]
        FunctionBodySyntax body) : this(asyncKeyword, name, parameters, body, FunctionFlavor.Async) { }

    [Nonterminal]
    public ResumableMethodSyntax([Terminal("async")] Token asyncKeyword, [Terminal("no-line-break")] Token sameLine,
        [Terminal("*")] Token star, TName name, [Terminal("(")] Token open,
        [GrammarContext(Enable = MethodReferences | Async | Generator, Disable = ResetFunctionContext)]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = MethodReferences | Async | Generator |
            (int)(GrammarFlags.YieldExpression | GrammarFlags.AwaitExpression), Disable = ResetFunctionContext)]
        FunctionBodySyntax body) : this(asyncKeyword, name, parameters, body, FunctionFlavor.AsyncGenerator) { }

    private ResumableMethodSyntax(Token start, TName name, FormalParametersSyntax parameters, FunctionBodySyntax body,
        FunctionFlavor flavor)
    {
        Start = start.Start;
        Name = name;
        Parameters = parameters;
        Body = body;
        Flavor = flavor;
        SyntaxDirectives.ValidateFunction(start, null, parameters, body.Statements, unique: true);
    }

    public int Start { get; }
    public TName Name { get; }
    public FormalParametersSyntax Parameters { get; }
    public FunctionBodySyntax Body { get; }
    public FunctionFlavor Flavor { get; }
}

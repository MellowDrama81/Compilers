using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal interface IControlSyntax;

internal sealed class ScriptControlSyntax : IScriptStatementSyntax, IModuleItemSyntax
{
    [Nonterminal]
    public ScriptControlSyntax(BlockSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(IfSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(TrySyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(ForSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(ForEachSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(WhileSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(WithSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(LabelledSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public ScriptControlSyntax(SwitchSyntax<IScriptStatementSyntax> statement) => Statement = statement;

    public IControlSyntax Statement { get; }
}

internal sealed class FunctionControlSyntax : IStatementSyntax
{
    [Nonterminal]
    public FunctionControlSyntax(BlockSyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(IfSyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(TrySyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(ForSyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(ForEachSyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(WhileSyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(WithSyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(LabelledSyntax<IStatementSyntax> statement) => Statement = statement;

    [Nonterminal]
    public FunctionControlSyntax(SwitchSyntax<IStatementSyntax> statement) => Statement = statement;

    public IControlSyntax Statement { get; }
}

internal sealed class BlockSyntax<TStatement> : IControlSyntax, IStrictValidatedSyntax where TStatement : class
{
    [Nonterminal]
    public BlockSyntax([Terminal("{")] Token open, StatementListSyntax<TStatement> statements,
        [Terminal("}")] Token close)
    {
        Statements = statements;
        parsedStrict = (open.Flags & TokenFlags.StrictContext) != 0;
        DeclarationValidation.Validate(statements.ToArray(), functionsAreLexical: true, allowDuplicateFunctions: !parsedStrict);
    }

    private readonly bool parsedStrict;

    public StatementListSyntax<TStatement> Statements { get; }

    public void ValidateStrict()
    {
        if (!parsedStrict)
            DeclarationValidation.Validate(Statements.ToArray(), functionsAreLexical: true, allowDuplicateFunctions: false);
    }
}

internal sealed class IfSyntax<TStatement> : IControlSyntax, IStrictValidatedSyntax where TStatement : class
{
    [Nonterminal]
    public IfSyntax([Terminal("if")] Token keyword, [Terminal("(")] Token open, IExpressionSyntax test,
        [Terminal(")")] Token close, [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)]
        TStatement consequent, [Terminal("no-else")] Token guard)
        : this(keyword, test, consequent, null) { }

    [Nonterminal]
    public IfSyntax([Terminal("if")] Token keyword, [Terminal("(")] Token open, IExpressionSyntax test,
        [Terminal(")")] Token close, [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)]
        TStatement consequent, [Terminal("else")] Token otherwise,
        [GrammarContext(Enable = (int)GrammarFlags.EmbeddedStatement)] TStatement alternate)
        : this(keyword, test, consequent, alternate) { }

    private IfSyntax(Token keyword, IExpressionSyntax test, TStatement consequent, TStatement? alternate)
    {
        EmbeddedStatement.Require(consequent, allowFunction: (keyword.Flags & TokenFlags.StrictContext) == 0);
        if (alternate is not null)
            EmbeddedStatement.Require(alternate, allowFunction: (keyword.Flags & TokenFlags.StrictContext) == 0);
        Test = test;
        Consequent = consequent;
        Alternate = alternate;
    }

    public IExpressionSyntax Test { get; }
    public TStatement Consequent { get; }
    public TStatement? Alternate { get; }

    public void ValidateStrict()
    {
        EmbeddedStatement.Require(Consequent);
        if (Alternate is not null) EmbeddedStatement.Require(Alternate);
    }

}

internal static class EmbeddedStatement
{
    public static void Require(object statement, bool allowFunction = false, bool allowLabelledFunction = false)
    {
        if (statement is VariableDeclarationSyntax declaration && declaration.Keyword.Value != "var")
            throw new EarlySyntaxError("A lexical declaration requires a statement list", declaration.Keyword.Start,
                declaration.Keyword.End);
        if (statement is ClassDeclarationSyntax @class)
            throw new EarlySyntaxError("A class declaration requires a statement list", @class.Name.Start, @class.Name.End);
        if (statement is SpecialFunctionSyntax { Name: Token name })
            throw new EarlySyntaxError("This declaration requires a statement list", name.Start, name.End);
        if (!allowLabelledFunction)
        {
            while (Unwrap(statement) is LabelledSyntax labelled)
            {
                statement = labelled.Statement;
                allowFunction = false;
            }
        }
        if (!allowFunction && statement is FunctionDeclarationSyntax function)
            throw new EarlySyntaxError("A function declaration requires a block here", function.Name.Start,
                function.Name.End);
    }

    internal static object Unwrap(object statement) => statement switch
    {
        ScriptControlSyntax script => script.Statement,
        FunctionControlSyntax function => function.Statement,
        _ => statement,
    };
}

internal sealed class TrySyntax<TStatement> : IControlSyntax where TStatement : class
{
    [Nonterminal]
    public TrySyntax([Terminal("try")] Token keyword, BlockSyntax<TStatement> body, CatchSyntax<TStatement> handler)
        : this(body, handler, null) { }

    [Nonterminal]
    public TrySyntax([Terminal("try")] Token keyword, BlockSyntax<TStatement> body,
        [Terminal("finally")] Token finallyKeyword, BlockSyntax<TStatement> finalizer) : this(body, null, finalizer) { }

    [Nonterminal]
    public TrySyntax([Terminal("try")] Token keyword, BlockSyntax<TStatement> body,
        CatchSyntax<TStatement> handler, [Terminal("finally")] Token finallyKeyword, BlockSyntax<TStatement> finalizer)
        : this(body, handler, finalizer) { }

    private TrySyntax(BlockSyntax<TStatement> body, CatchSyntax<TStatement>? handler, BlockSyntax<TStatement>? finalizer)
    {
        Body = body;
        Handler = handler;
        Finalizer = finalizer;
    }

    public BlockSyntax<TStatement> Body { get; }
    public CatchSyntax<TStatement>? Handler { get; }
    public BlockSyntax<TStatement>? Finalizer { get; }
}

internal sealed class CatchSyntax<TStatement> where TStatement : class
{
    [Nonterminal]
    public CatchSyntax([Terminal("catch")] Token keyword, BlockSyntax<TStatement> body) => Body = body;

    [Nonterminal]
    public CatchSyntax([Terminal("catch")] Token keyword, [Terminal("(")] Token open,
        BindingSyntax binding, [Terminal(")")] Token close, BlockSyntax<TStatement> body)
    {
        Binding = binding;
        Body = body;
        bool strict = (keyword.Flags & TokenFlags.StrictContext) != 0;
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (Token name in binding.Identifiers)
        {
            if (strict) SyntaxDirectives.RequireStrictBinding(name);
            if (!names.Add(name.Value!)) throw new EarlySyntaxError("Duplicate catch binding", name.Start, name.End);
        }
        TStatement[] statements = body.Statements.ToArray();
        DeclarationValidation.Validate(statements, functionsAreLexical: true,
            allowDuplicateFunctions: !strict, parameters: binding.Identifiers);
        if (binding.Pattern is not IdentifierSyntax)
            foreach (TStatement statement in statements)
                DeclarationValidation.RequireNoVarConflicts(statement, binding.Identifiers);
    }

    public BindingSyntax? Binding { get; }
    public BlockSyntax<TStatement> Body { get; }
}

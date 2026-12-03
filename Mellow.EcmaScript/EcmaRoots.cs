using Mellow.Compilers;
using Mellow.EcmaScript.Syntax;

namespace Mellow.EcmaScript;

public abstract class EcmaRoot
{
    internal EcmaRoot() { }

    public EcmaSyntaxTree Tree { get; internal set; } = null!;
}

[TokenGrammar(typeof(ScriptGrammar))]
public sealed class ScriptRoot : EcmaRoot
{
    [Nonterminal]
    internal ScriptRoot(StatementListSyntax<IScriptStatementSyntax> statements) => Statements = statements;

    internal StatementListSyntax<IScriptStatementSyntax> Statements { get; }
}

[TokenGrammar(typeof(ModuleGrammar))]
public sealed class ModuleRoot : EcmaRoot
{
    [Nonterminal]
    internal ModuleRoot(StatementListSyntax<IModuleItemSyntax> items) => Items = items;

    internal StatementListSyntax<IModuleItemSyntax> Items { get; }
}

[TokenGrammar(typeof(EvalGrammar))]
public sealed class EvalRoot : EcmaRoot
{
    [Nonterminal]
    internal EvalRoot(StatementListSyntax<IScriptStatementSyntax> statements) => Statements = statements;

    internal StatementListSyntax<IScriptStatementSyntax> Statements { get; }
}

public sealed record EvalParseOptions(bool StrictCaller = false, string? SourceName = null) : ParseOptions(SourceName)
{
    internal EvalSyntaxContext Caller { get; init; }
}

internal sealed class ScriptGrammar : ITokenGrammar<ScriptRoot>
{
    public TokenGrammarInput<ScriptRoot> Create(string source, ParseOptions? options) =>
        ParseGoals.CreateScriptInput<ScriptRoot>(new SourceText(source, options?.SourceName), default);
}

internal sealed class ModuleGrammar : ITokenGrammar<ModuleRoot>
{
    public TokenGrammarInput<ModuleRoot> Create(string source, ParseOptions? options)
    {
        SourceText text = new(source, options?.SourceName);
        return ParseGoals.CreateRootInput<ModuleRoot>(text, annexB: false, strict: true,
            GrammarFlags.Module | GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression);
    }
}

internal sealed class EvalGrammar : ITokenGrammar<EvalRoot>
{
    public TokenGrammarInput<EvalRoot> Create(string source, ParseOptions? options)
    {
        EvalSyntaxContext caller = options is EvalParseOptions eval
            ? eval.Caller with { Strict = eval.StrictCaller || eval.Caller.Strict }
            : default;
        return ParseGoals.CreateScriptInput<EvalRoot>(new SourceText(source, options?.SourceName), caller);
    }
}

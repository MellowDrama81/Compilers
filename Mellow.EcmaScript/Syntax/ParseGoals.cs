using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal static class ParseGoals
{
    public static StatementListSyntax<IScriptStatementSyntax> Script(string text, string? sourceName = null) =>
        Parser.Parse<ScriptRoot>(text, new ParseOptions(sourceName)).Statements;

    public static StatementListSyntax<IScriptStatementSyntax> Eval(string text, bool strictCaller, string? sourceName = null) =>
        Parser.Parse<EvalRoot>(text, new EvalParseOptions(strictCaller, sourceName)).Statements;

    public static StatementListSyntax<IScriptStatementSyntax> Eval(string text, EvalSyntaxContext caller,
        string? sourceName = null) =>
        Parser.Parse<EvalRoot>(text, new EvalParseOptions(SourceName: sourceName) { Caller = caller }).Statements;

    public static StatementListSyntax<IModuleItemSyntax> Module(string text, string? sourceName = null) =>
        Parser.Parse<ModuleRoot>(text, new ParseOptions(sourceName)).Items;

    internal static TokenGrammarInput<T> CreateScriptInput<T>(SourceText source, EvalSyntaxContext caller)
        where T : EcmaRoot
    {
        bool strict = caller.Strict || caller.InDerivedConstructor || caller.InFieldInitializer;
        GrammarFlags flags = GrammarFlags.None;
        if (caller.InFunction || caller.InMethod || caller.InDerivedConstructor || caller.InFieldInitializer)
            flags |= GrammarFlags.NewTarget;
        if (caller.InMethod || caller.InDerivedConstructor || caller.InFieldInitializer)
            flags |= GrammarFlags.SuperProperty;
        if (caller.InDerivedConstructor) flags |= GrammarFlags.SuperCall;
        if (caller.InFieldInitializer) flags |= GrammarFlags.ForbidArguments;

        var input = CreateRootInput<T>(source, annexB: true, strict, flags, caller.PrivateNames);
        if (strict) return input;
        return input with
        {
            Retry = root => SyntaxDirectives.UseStrict((StatementListSyntax<IScriptStatementSyntax>)root.Children[0].Value) is null
                ? null
                : CreatePass(source, annexB: true, strict: true, grammar: flags,
                    privateNames: caller.PrivateNames, selectSyntax: tree => tree.Children[0]),
        };
    }

    public static DynamicFunctionSyntax DynamicFunction(string parameters, string body, string? sourceName = null) =>
        DynamicFunction(parameters, body, FunctionFlavor.Ordinary, sourceName);

    public static DynamicFunctionSyntax DynamicFunction(string parameters, string body, FunctionFlavor flavor,
        string? sourceName = null, Action<SourceText, TokenParseNode>? captureParameters = null,
        Action<SourceText, TokenParseNode>? captureBody = null)
    {
        SourceText parameterSource = new SourceText(parameters, sourceName);
        SourceText bodySource = new SourceText(body, sourceName);
        GrammarFlags bodyFlags = GrammarFlags.NewTarget | (flavor switch
        {
            FunctionFlavor.Ordinary => GrammarFlags.None,
            FunctionFlavor.Generator => GrammarFlags.YieldReserved | GrammarFlags.YieldExpression,
            FunctionFlavor.Async => GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression,
            FunctionFlavor.AsyncGenerator => GrammarFlags.YieldReserved | GrammarFlags.YieldExpression |
                GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression,
            _ => throw new ArgumentOutOfRangeException(nameof(flavor)),
        });
        GrammarFlags parameterFlags = bodyFlags & ~(GrammarFlags.YieldExpression | GrammarFlags.AwaitExpression);
        TokenParseNode? parameterTree = null;
        TokenParseNode? bodyTree = null;
        Action<TokenParseNode>? rememberBody = captureBody is null ? null : tree => bodyTree = tree;
        FormalParametersSyntax formals = Parse<FormalParametersSyntax>(parameterSource, annexB: true, hashbang: false,
            grammar: parameterFlags, captureTree: captureParameters is null ? null : tree => parameterTree = tree,
            initialLineStart: false);
        var statements = Parse<StatementListSyntax<IStatementSyntax>>(bodySource, annexB: true, hashbang: false,
            grammar: bodyFlags, captureTree: rememberBody);
        Token? directive = SyntaxDirectives.UseStrict(statements);
        if (directive is not null && !formals.IsSimple)
            throw new EcmaSyntaxException("A function with non-simple parameters cannot declare 'use strict'",
                bodySource.Span(directive.Value.Start, directive.Value.End));
        try
        {
            SyntaxDirectives.ValidateParameters(formals, strictDirective: null, strict: directive is not null);
        }
        catch (EarlySyntaxError exception)
        {
            throw new EcmaSyntaxException(exception.Message, parameterSource.Span(exception.Start, exception.End));
        }
        if (directive is not null)
            statements = Parse<StatementListSyntax<IStatementSyntax>>(bodySource, annexB: true, strict: true,
                hashbang: false, grammar: bodyFlags, captureTree: rememberBody);
        try
        {
            DeclarationValidation.Validate(statements.ToArray(), functionsAreLexical: false, allowDuplicateFunctions: false,
                formals.Items.SelectMany(parameter => parameter.Binding.Identifiers));
        }
        catch (EarlySyntaxError exception)
        {
            throw new EcmaSyntaxException(exception.Message, bodySource.Span(exception.Start, exception.End));
        }
        captureParameters?.Invoke(parameterSource, parameterTree!);
        captureBody?.Invoke(bodySource, bodyTree!);
        return new DynamicFunctionSyntax(formals, statements, flavor);
    }

    internal static T Parse<T>(SourceText source, bool annexB, bool strict = false, bool hashbang = true,
        GrammarFlags grammar = GrammarFlags.None, IReadOnlyCollection<string>? privateNames = null,
        Action<TokenParseNode>? captureTree = null, bool initialLineStart = true) =>
        new TokenGrammarInput<T>(CreatePass(source, annexB, strict, hashbang, grammar, privateNames, initialLineStart: initialLineStart))
        {
            Complete = captureTree is null ? null : (_, node) => captureTree(node),
        }.Parse();

    internal static TokenGrammarInput<T> CreateRootInput<T>(SourceText source, bool annexB, bool strict,
        GrammarFlags grammar, IReadOnlyCollection<string>? privateNames = null) where T : EcmaRoot =>
        new(CreatePass(source, annexB, strict, grammar: grammar, privateNames: privateNames,
            selectSyntax: root => root.Children[0]))
        {
            Complete = (root, tree) => root.Tree = new EcmaSyntaxTree(source, tree.Children[0]),
        };

    private static TokenGrammarPass CreatePass(SourceText source, bool annexB, bool strict = false,
        bool hashbang = true, GrammarFlags grammar = GrammarFlags.None, IReadOnlyCollection<string>? privateNames = null,
        Func<TokenParseNode, TokenParseNode>? selectSyntax = null, bool initialLineStart = true)
    {
        var terminals = new EcmaTerminals(source, annexB);
        var tokens = new LexicalTokenSource<Token, EcmaSyntaxException>(EcmaLexicalGrammar.Bind(source, annexB, hashbang, initialLineStart),
            token => token.Kind == TokenKind.EndOfFile, terminals.Match);
        GrammarFlags flags = grammar | (strict ? GrammarFlags.Strict : GrammarFlags.None);
        return new TokenGrammarPass(tokens, (int)flags)
        {
            Validate = tree => SyntaxTreeValidation.Validate(selectSyntax?.Invoke(tree) ?? tree, privateNames, flags),
            TranslateError = error => error switch
            {
                EarlySyntaxError early => new EcmaSyntaxException(early.Message, source.Span(early.Start, early.End)),
                TokenParseException parse => LocateError(parse),
                _ => error,
            },
        };

        Exception LocateError(TokenParseException error)
        {
            if (tokens.ErrorAt(error.Offset) is { } lexicalError) return lexicalError;
            if (tokens.Read(error.Offset) is Token unexpected)
                return new EcmaSyntaxException("Unexpected token", source.Span(unexpected.Start, unexpected.End));
            return tokens.ErrorAt(error.Offset) ?? (Exception)error;
        }
    }

}

internal readonly record struct EvalSyntaxContext(bool Strict = false, bool InFunction = false, bool InMethod = false,
    bool InDerivedConstructor = false, bool InFieldInitializer = false, IReadOnlyCollection<string>? PrivateNames = null);

internal sealed record DynamicFunctionSyntax(FormalParametersSyntax Parameters, StatementListSyntax<IStatementSyntax> Body,
    FunctionFlavor Flavor);

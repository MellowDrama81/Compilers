using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal static class ParseGoals
{
    public static StatementListSyntax<IScriptStatementSyntax> Script(string text, string? sourceName = null,
        Action<SourceText, TokenParseNode>? capture = null) => Eval(text, strictCaller: false, sourceName, capture);

    public static StatementListSyntax<IScriptStatementSyntax> Eval(string text, bool strictCaller, string? sourceName = null,
        Action<SourceText, TokenParseNode>? capture = null)
        => Eval(text, new EvalSyntaxContext(Strict: strictCaller), sourceName, capture);

    public static StatementListSyntax<IScriptStatementSyntax> Eval(string text, EvalSyntaxContext caller,
        string? sourceName = null, Action<SourceText, TokenParseNode>? capture = null)
    {
        SourceText source = new SourceText(text, sourceName);
        bool strict = caller.Strict || caller.InDerivedConstructor || caller.InFieldInitializer;
        GrammarFlags flags = GrammarFlags.None;
        if (caller.InFunction || caller.InMethod || caller.InDerivedConstructor || caller.InFieldInitializer)
            flags |= GrammarFlags.NewTarget;
        if (caller.InMethod || caller.InDerivedConstructor || caller.InFieldInitializer)
            flags |= GrammarFlags.SuperProperty;
        if (caller.InDerivedConstructor) flags |= GrammarFlags.SuperCall;
        if (caller.InFieldInitializer) flags |= GrammarFlags.ForbidArguments;
        TokenParseNode? tree = null;
        Action<TokenParseNode>? remember = capture is null ? null : value => tree = value;
        var script = Parse<StatementListSyntax<IScriptStatementSyntax>>(source, annexB: true, strict: strict,
            grammar: flags, privateNames: caller.PrivateNames, captureTree: remember);
        if (!strict && SyntaxDirectives.UseStrict(script) is not null)
            script = Parse<StatementListSyntax<IScriptStatementSyntax>>(source, annexB: true, strict: true,
                grammar: flags, privateNames: caller.PrivateNames, captureTree: remember);
        capture?.Invoke(source, tree!);
        return script;
    }

    public static StatementListSyntax<IModuleItemSyntax> Module(string text, string? sourceName = null,
        Action<SourceText, TokenParseNode>? capture = null)
    {
        SourceText source = new(text, sourceName);
        return Parse<StatementListSyntax<IModuleItemSyntax>>(source, annexB: false, strict: true,
            grammar: GrammarFlags.Module | GrammarFlags.AwaitReserved | GrammarFlags.AwaitExpression,
            captureTree: capture is null ? null : tree => capture(source, tree));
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
            grammar: parameterFlags, captureTree: captureParameters is null ? null : tree => parameterTree = tree);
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
        Action<TokenParseNode>? captureTree = null)
    {
        var terminals = new EcmaTerminals(source, annexB);
        var tokens = new LexicalTokenSource<Token, EcmaSyntaxException>(EcmaLexicalGrammar.Bind(source, annexB, hashbang),
            token => token.Kind == TokenKind.EndOfFile, terminals.Match);
        GrammarFlags flags = grammar | (strict ? GrammarFlags.Strict : GrammarFlags.None);
        try
        {
            return TokenGrammarParser.Parse<T>(tokens, (int)flags, tree =>
            {
                SyntaxTreeValidation.Validate(tree, privateNames, flags);
                captureTree?.Invoke(tree);
            });
        }
        catch (EarlySyntaxError error)
        {
            throw new EcmaSyntaxException(error.Message, source.Span(error.Start, error.End));
        }
        catch (TokenParseException error)
        {
            if (tokens.ErrorAt(error.Offset) is { } lexicalError) throw lexicalError;
            if (tokens.Read(error.Offset) is Token unexpected)
                throw new EcmaSyntaxException("Unexpected token", source.Span(unexpected.Start, unexpected.End));
            throw tokens.ErrorAt(error.Offset)!;
        }
    }
}

internal readonly record struct EvalSyntaxContext(bool Strict = false, bool InFunction = false, bool InMethod = false,
    bool InDerivedConstructor = false, bool InFieldInitializer = false, IReadOnlyCollection<string>? PrivateNames = null);

internal sealed record DynamicFunctionSyntax(FormalParametersSyntax Parameters, StatementListSyntax<IStatementSyntax> Body,
    FunctionFlavor Flavor);

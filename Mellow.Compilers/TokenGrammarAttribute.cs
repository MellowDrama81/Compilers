namespace Mellow.Compilers;

/// <summary>Selects a token grammar for a root parsed through <see cref="Parser"/>.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class TokenGrammarAttribute(Type definition) : Attribute
{
    public Type Definition { get; } = definition;
}

public record ParseOptions(string? SourceName = null);

/// <summary>Creates the token source and hooks for one parse of a root.</summary>
public interface ITokenGrammar<T>
{
    TokenGrammarInput<T> Create(string source, ParseOptions? options);
}

public sealed record TokenGrammarPass(ITokenSource Source, int Context = 0)
{
    public Action<TokenParseNode>? Validate { get; init; }
    public Func<Exception, Exception>? TranslateError { get; init; }
}

public sealed record TokenGrammarInput<T>(TokenGrammarPass Initial)
{
    /// <summary>Optionally supplies a second pass before the completion hook runs.</summary>
    public Func<TokenParseNode, TokenGrammarPass?>? Retry { get; init; }
    public Action<T, TokenParseNode>? Complete { get; init; }

    public T Parse()
    {
        (T value, TokenParseNode tree) = Read(Initial);
        var retry = Retry?.Invoke(tree);
        if (retry is not null) (value, tree) = Read(retry);
        Complete?.Invoke(value, tree);
        return value;
    }

    private static (T Value, TokenParseNode Tree) Read(TokenGrammarPass pass)
    {
        TokenParseNode? tree = null;
        try
        {
            T value = TokenGrammarParser.Parse<T>(pass.Source, pass.Context, node =>
            {
                pass.Validate?.Invoke(node);
                tree = node;
            });
            return (value, tree!);
        }
        catch (Exception error) when (pass.TranslateError is not null)
        {
            Exception translated = pass.TranslateError(error);
            if (ReferenceEquals(translated, error)) throw;
            throw translated;
        }
    }
}

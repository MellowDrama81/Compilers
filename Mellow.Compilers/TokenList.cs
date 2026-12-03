namespace Mellow.Compilers;

/// <summary>Stores a left-recursive list without copying its prefix at every production.</summary>
public abstract class TokenList<T> where T : class
{
    protected TokenList() { }

    protected TokenList(TokenList<T>? previous, T last)
    {
        Previous = previous;
        Last = last;
        Count = (previous?.Count ?? 0) + 1;
    }

    public TokenList<T>? Previous { get; }
    public T? Last { get; }
    public int Count { get; }

    public T[] ToArray()
    {
        T[] items = new T[Count];
        TokenList<T>? node = this;
        for (int index = items.Length - 1; index >= 0; index--, node = node!.Previous)
            items[index] = node!.Last!;
        return items;
    }
}

/// <summary>Recognizes zero or more consecutive items.</summary>
public sealed class RepeatedTokens<T> : TokenList<T> where T : class
{
    [Nonterminal]
    public RepeatedTokens() { }

    [Nonterminal]
    public RepeatedTokens(RepeatedTokens<T> previous, T item) : base(previous, item) { }
}

/// <summary>Recognizes one or more items separated by a grammar-defined separator.</summary>
public sealed class SeparatedTokens<T, TSeparator> : TokenList<T> where T : class
{
    [Nonterminal]
    public SeparatedTokens(T item) : base(null, item) { }

    [Nonterminal]
    public SeparatedTokens(SeparatedTokens<T, TSeparator> previous, TSeparator separator, T item) : base(previous, item) { }

    public new T Last => base.Last!;
}

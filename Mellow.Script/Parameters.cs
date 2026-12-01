using Mellow.Compilers;

namespace Mellow.Script
{
    /// <summary>
    /// A function's parameter list, between the brackets: <c>a, b</c>, optionally ending with a rest parameter,
    /// <c>a, ...rest</c> or <c>...rest</c>, which collects the remaining arguments into a list. As in JavaScript, the rest
    /// parameter must come last, with no trailing comma.
    /// </summary>
    public class Parameters : ISourceNode
    {
        [Nonterminal]
        public Parameters([Separator(",")] IEnumerable<Token<Patterns.Identifier>> names)
            : this(names, null) { }

        [Nonterminal]
        public Parameters([Separator(",")] IEnumerable<Token<Patterns.Identifier>> names, [Literal(",")] Token comma, [Literal("...")] Token dots, Token<Patterns.Identifier> rest)
            : this(names, rest) { }

        [Nonterminal]
        public Parameters([Literal("...")] Token dots, Token<Patterns.Identifier> rest)
            : this(Array.Empty<Token<Patterns.Identifier>>(), rest) { }

        private Parameters(IEnumerable<Token<Patterns.Identifier>> names, Token<Patterns.Identifier>? rest)
        {
            Names = names.Select(name => name.Value).ToArray();
            Rest = rest?.Value;
        }

        /// <summary>No parameters: <c>()</c>.</summary>
        public static Parameters None { get; } = new Parameters(Array.Empty<Token<Patterns.Identifier>>(), null);

        /// <summary>The named parameters, in order, not including the rest parameter.</summary>
        public IReadOnlyList<string> Names { get; }

        /// <summary>The rest parameter's name, or <c>null</c> if there isn't one.</summary>
        public string? Rest { get; }

        public override string ToString() =>
            string.Join(", ", Rest is null ? Names : Names.Append("..." + Rest));
    }
}

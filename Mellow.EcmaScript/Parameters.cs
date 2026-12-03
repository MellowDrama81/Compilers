using Mellow.Compilers;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// A function's parameter list, between the brackets. Each parameter is a name or a destructuring pattern, with an
    /// optional default: <c>a, b = 1, {x, y}, [first, ...others] = []</c>. The list can end with a rest parameter,
    /// <c>...rest</c>, which collects the remaining arguments into a list. As in JavaScript, the rest parameter must
    /// come last, with no trailing comma.
    /// </summary>
    public class Parameters : ISourceNode
    {
        [Nonterminal]
        public Parameters([Separator(",")] IEnumerable<BindingElement> elements)
            : this(elements, null) { }

        [Nonterminal]
        public Parameters([Separator(",")] IEnumerable<BindingElement> elements, [Literal(",")] Token comma, [Literal("...")] Token dots, IBindingTarget rest)
            : this(elements, rest) { }

        [Nonterminal]
        public Parameters([Literal("...")] Token dots, IBindingTarget rest)
            : this(Array.Empty<BindingElement>(), rest) { }

        private Parameters(IEnumerable<BindingElement> elements, IBindingTarget? rest)
        {
            Elements = elements.ToArray();
            Rest = rest is null ? null : new BindingElement(rest, null);
            BindsArguments = Elements.Append(Rest).Any(element => element?.Target.Names.Contains("arguments") == true);
        }

        /// <summary>Plain named parameters, as a host might create them.</summary>
        internal static Parameters FromNames(IEnumerable<string> names, string? rest) =>
            new Parameters(names.Select(name => new BindingElement(new BindingName(name), null)), rest is null ? null : new BindingName(rest));

        /// <summary>One parameter, as a setter has.</summary>
        internal static Parameters Single(BindingElement element) => new Parameters(new[] { element }, null);

        /// <summary>No parameters: <c>()</c>.</summary>
        public static Parameters None { get; } = new Parameters(Array.Empty<BindingElement>(), null);

        /// <summary>The parameters, in order, not including the rest parameter.</summary>
        public IReadOnlyList<BindingElement> Elements { get; }

        /// <summary>The rest parameter, or <c>null</c> if there isn't one.</summary>
        public BindingElement? Rest { get; }

        /// <summary>Whether a parameter is called <c>args</c>, which then replaces the built-in <c>args</c> list.</summary>
        public bool BindsArguments { get; }

        public override string ToString() =>
            string.Join(", ", Rest is null ? Elements.Select(element => element.ToString()) : Elements.Select(element => element.ToString()).Append("..." + Rest));
    }
}

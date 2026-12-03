using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Initialisers
{
    /// <summary>A regular expression literal, <c>/ab+c/gi</c>. Each evaluation creates a new <see cref="RegexValue"/>, as in JavaScript.</summary>
    public class RegexInitialiser : IFactor
    {
        [Nonterminal]
        public RegexInitialiser(Token<Patterns.RegularExpression> token)
        {
            int closing = token.Value.LastIndexOf('/');
            Source = token.Value[1..closing];
            Flags = token.Value[(closing + 1)..];
        }

        public string Source { get; }
        public string Flags { get; }

        // The pattern is compiled (and checked) when evaluated rather than here: constructors also run on partial
        // parses, so they mustn't throw.
        public IValue Resolve(Context context) => new RegexValue(Source, Flags);

        public override string ToString() => $"/{Source}/{Flags}";
    }
}

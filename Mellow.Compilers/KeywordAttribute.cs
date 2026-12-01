using Mellow.Compilers.Rules;

namespace Mellow.Compilers
{
    /// <summary>
    /// Matches a keyword: like <see cref="LiteralAttribute"/>, but only where the keyword is a whole word, so it isn't
    /// followed by a letter, digit or <c>_</c>. With <c>[Keyword("var")] Token</c>, the start of <c>variable</c> isn't
    /// read as <c>var</c> followed by <c>iable</c>; <c>var x</c>, <c>var(</c> and <c>var</c> at the end of the input are fine.
    /// </summary>
    /// <remarks>
    /// The parser reads one character at a time, so it can't look ahead before a token completes. Instead a keyword
    /// completes on condition: the rule that reads it carries on, but only if the next character isn't a word character.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Parameter)]
    public class KeywordAttribute : Attribute
    {
        /// <param name="value">The keyword.</param>
        /// <param name="extraWordCharacters">Characters besides letters, digits and <c>_</c> that can continue a word, e.g. <c>"$"</c>.</param>
        public KeywordAttribute(string value, string extraWordCharacters = "")
        {
            Value = value;
            ExtraWordCharacters = extraWordCharacters;
        }

        public string Value { get; }
        public string ExtraWordCharacters { get; }

        /// <summary>The characters that mustn't follow the keyword.</summary>
        public Rule WordCharacters => Rule.Any(new Rule[] { Rule.LetterOrDigit, '_' }.Concat(ExtraWordCharacters.Select(character => (Rule)character)));
    }
}

using System.Text;
using Mellow.Compilers;
using Mellow.Script.Constants;
using Mellow.Script.Operators;
using Mellow.Script.Values;

namespace Mellow.Script.Initialisers
{
    /// <summary>
    /// A template literal: <c>`Hello, ${name}!`</c>. The text can span lines, and each <c>${expression}</c> is
    /// evaluated in order and converted to text as <c>+</c> would (see <see cref="Patterns.Template"/> for how it's
    /// split into tokens).
    /// </summary>
    public class TemplateInitialiser : IFactor
    {
        [Nonterminal]
        public TemplateInitialiser(Token<Patterns.Template> template)
        {
            Texts = new[] { Cook(template.Value, 1, 1) };
            Substitutions = Array.Empty<IResolvable>();
        }

        [Nonterminal]
        public TemplateInitialiser(Token<Patterns.TemplateHead> head, IResolvable substitution, Token<Patterns.TemplateTail> tail)
            : this(head, substitution, Array.Empty<TemplateSpan>(), tail) { }

        [Nonterminal]
        public TemplateInitialiser(Token<Patterns.TemplateHead> head, IResolvable substitution, IEnumerable<TemplateSpan> spans, Token<Patterns.TemplateTail> tail)
        {
            TemplateSpan[] middle = spans.ToArray();
            Texts = new[] { Cook(head.Value, 1, 2) }
                .Concat(middle.Select(span => span.Text))
                .Append(Cook(tail.Value, 1, 1))
                .ToArray();
            Substitutions = new[] { substitution }.Concat(middle.Select(span => span.Substitution)).ToArray();
        }

        /// <summary>The text around the substitutions, with escapes resolved: one more than there are substitutions.</summary>
        public IReadOnlyList<string> Texts { get; }

        /// <summary>The <c>${...}</c> expressions, in order.</summary>
        public IReadOnlyList<IResolvable> Substitutions { get; }

        public IValue Resolve(Context context)
        {
            if (Substitutions.Count == 0) return new StringValue(Texts[0]);

            StringBuilder builder = new StringBuilder(Texts[0]);
            for (int index = 0; index < Substitutions.Count; index++)
            {
                builder.Append(Substitutions[index].Resolve(context).AsString());
                builder.Append(Texts[index + 1]);
            }
            return new StringValue(builder.ToString());
        }

        /// <summary>
        /// A token's text without its delimiters, with escapes resolved. As in JavaScript, line breaks in the source
        /// (<c>\r\n</c> or <c>\r</c>) become <c>\n</c>, whatever the file uses.
        /// </summary>
        internal static string Cook(string token, int start, int end) =>
            token.Substring(start, token.Length - start - end).Replace("\r\n", "\n").Replace('\r', '\n').Unescape();

        public override string ToString()
        {
            StringBuilder builder = new StringBuilder("`").Append(Texts[0]);
            for (int index = 0; index < Substitutions.Count; index++)
                builder.Append("${").Append(Substitutions[index]).Append('}').Append(Texts[index + 1]);
            return builder.Append('`').ToString();
        }
    }

    /// <summary>A substitution after the first, with the text before it: <c>} and ${expression</c>.</summary>
    public class TemplateSpan : ISourceNode
    {
        [Nonterminal]
        public TemplateSpan(Token<Patterns.TemplateMiddle> text, IResolvable substitution)
        {
            Text = TemplateInitialiser.Cook(text.Value, 1, 2);
            Substitution = substitution;
        }

        /// <summary>The text before the substitution, with escapes resolved.</summary>
        public string Text { get; }
        public IResolvable Substitution { get; }
    }
}

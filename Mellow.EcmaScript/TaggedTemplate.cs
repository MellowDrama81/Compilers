using Mellow.Compilers;
using Mellow.EcmaScript.Initialisers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// A tagged template: <c>tag`a ${x} b`</c> calls <c>tag(["a ", " b"], x)</c>, as in JavaScript. The first argument
    /// is a list of the text pieces with escapes resolved, and its <c>raw</c> property lists them as written. The tag
    /// can return anything, not just text. Calling a property (<c>obj.tag`...`</c>) passes <c>obj</c> as <c>this</c>.
    /// </summary>
    public class TaggedTemplate : IPostfix, IChainLink
    {
        [Nonterminal]
        public TaggedTemplate(IPostfix tag, TemplateInitialiser template)
        {
            Tag = tag;
            Template = template;
        }

        public IPostfix Tag { get; }
        public TemplateInitialiser Template { get; }

        public IValue Resolve(Context context) => Chain.End(ResolveLink(context));

        IValue? IChainLink.ResolveLink(Context context) => ResolveLink(context);

        // As in JavaScript, the tag is evaluated first, then the substitutions, then the call is made.
        private IValue? ResolveLink(Context context)
        {
            IValue thisValue = UndefinedValue.Instance;
            IValue? function = Tag is IReference reference
                ? reference.ResolveReference(context, out thisValue)
                : Chain.Resolve(Tag, context);

            if (function is null) return null;
            if (function is not IFunction callable)
                throw new Exception($"{Tag} is not a function, so it can't tag a template");

            // A new list each time, so a tag that changes it doesn't affect later calls. (JavaScript reuses one frozen
            // list per template.)
            ListValue strings = new ListValue(Template.Texts.Select(text => (IValue)new StringValue(text)))
            {
                Extra = new Dictionary<string, IValue>
                {
                    ["raw"] = new ListValue(Template.Raws.Select(raw => (IValue)new StringValue(raw))),
                },
            };

            IValue[] arguments = new IValue[] { strings }
                .Concat(Template.Substitutions.Select(substitution => substitution.Resolve(context)))
                .ToArray();
            return callable.Call(thisValue, arguments);
        }

        public override string ToString() => $"{Tag}{Template}";
    }
}

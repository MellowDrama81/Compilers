using Mellow.Compilers;
using Mellow.Script.Constants;
using Mellow.Script.Values;

namespace Mellow.Script.Initialisers
{
    /// <summary>
    /// An object literal: <c>{ name: "Ann", "full name": x, 1: true, ...other }</c>, <c>{}</c>. A trailing comma is allowed.
    /// Evaluates to a new <see cref="ObjectValue"/>.
    /// </summary>
    /// <remarks>
    /// As in JavaScript, a statement that starts with <c>{</c> is a block, so <c>{};</c> is an empty block followed by an
    /// empty statement. Both readings do nothing, so it doesn't matter which one the parser picks.
    /// </remarks>
    public class ObjectInitialiser : IFactor
    {
        [Nonterminal]
        public ObjectInitialiser([Literal("{")] Token leftBrace, [Separator(",")] IEnumerable<PropertyInitialiser> properties, [Literal("}")] Token rightBrace)
        {
            Properties = properties.ToArray();
        }

        [Nonterminal]
        public ObjectInitialiser([Literal("{")] Token leftBrace, [Separator(",")] IEnumerable<PropertyInitialiser> properties, [Literal(",")] Token trailingComma, [Literal("}")] Token rightBrace)
        {
            Properties = properties.ToArray();
        }

        [Nonterminal]
        public ObjectInitialiser([Literal("{")] Token leftBrace, [Literal("}")] Token rightBrace)
        {
            Properties = Array.Empty<PropertyInitialiser>();
        }

        public IReadOnlyList<PropertyInitialiser> Properties { get; }

        public IValue Resolve(Context context)
        {
            ObjectValue result = new ObjectValue(UndefinedValue.Instance);
            foreach (PropertyInitialiser property in Properties)
            {
                IValue value = property.Value.Resolve(context);
                if (property.Key is null)
                {
                    foreach (KeyValuePair<IValue, IValue> copied in Spread.Properties(value))
                        result[copied.Key] = copied.Value;
                }
                else
                {
                    result[property.Key] = value;
                }
            }
            return result;
        }

        public override string ToString() => $"{{{string.Join(", ", Properties)}}}";
    }

    /// <summary>
    /// One <c>key: value</c> pair in an object literal, where the key is a name, a string or an integer; or a spread,
    /// <c>...source</c>, which copies <c>source</c>'s own properties. Later properties replace earlier ones with the
    /// same key, so <c>{...defaults, ...options}</c> lets <c>options</c> win.
    /// </summary>
    public class PropertyInitialiser : ISourceNode
    {
        [Nonterminal]
        public PropertyInitialiser(Token<Patterns.IdentifierName> name, [Literal(":")] Token colon, IResolvable value)
        {
            Key = new StringValue(name.Value);
            Value = value;
        }

        [Nonterminal]
        public PropertyInitialiser(StringConstant name, [Literal(":")] Token colon, IResolvable value)
        {
            Key = name.Value;
            Value = value;
        }

        [Nonterminal]
        public PropertyInitialiser(IntegerConstant name, [Literal(":")] Token colon, IResolvable value)
        {
            Key = name.Value;
            Value = value;
        }

        [Nonterminal]
        public PropertyInitialiser([Literal("...")] Token dots, IResolvable value)
        {
            Key = null;
            Value = value;
        }

        /// <summary>The key, or <c>null</c> for a spread.</summary>
        public IValue? Key { get; }
        public IResolvable Value { get; }

        public override string ToString() => Key is null ? $"...{Value}" : $"{Key}: {Value}";
    }
}

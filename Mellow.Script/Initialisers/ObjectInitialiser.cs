using Mellow.Compilers;
using Mellow.Script.Constants;
using Mellow.Script.Values;

namespace Mellow.Script.Initialisers
{
    /// <summary>
    /// An object literal: <c>{ name: "Ann", "full name": x, 1: true }</c>, <c>{}</c>. A trailing comma is allowed.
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
                result[property.Key] = property.Value.Resolve(context);
            return result;
        }

        public override string ToString() => $"{{{string.Join(", ", Properties)}}}";
    }

    /// <summary>One <c>key: value</c> pair in an object literal. The key is a name, a string or an integer.</summary>
    public class PropertyInitialiser : ISourceNode
    {
        [Nonterminal]
        public PropertyInitialiser(Token<Patterns.Identifier> name, [Literal(":")] Token colon, IResolvable value)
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

        public IValue Key { get; }
        public IResolvable Value { get; }

        public override string ToString() => $"{Key}: {Value}";
    }
}

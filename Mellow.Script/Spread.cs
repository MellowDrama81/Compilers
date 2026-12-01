using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// An item in a call's arguments or an array literal: an expression, or a spread (<c>...list</c>) whose items are
    /// inserted in its place.
    /// </summary>
    public class Element : ISourceNode
    {
        [Nonterminal]
        public Element(IResolvable value)
        {
            Value = value;
        }

        [Nonterminal]
        public Element([Literal("...")] Token dots, IResolvable value)
        {
            Value = value;
            IsSpread = true;
        }

        public IResolvable Value { get; }

        /// <summary>Whether this is <c>...value</c>.</summary>
        public bool IsSpread { get; }

        /// <summary>Evaluates the elements in order, spreading the ones that are spreads.</summary>
        public static IValue[] ResolveAll(IReadOnlyList<Element> elements, Context context)
        {
            List<IValue> values = new List<IValue>(elements.Count);
            foreach (Element element in elements)
            {
                IValue value = element.Value.Resolve(context);
                if (element.IsSpread) values.AddRange(Spread.Items(value, element.Value));
                else values.Add(value);
            }
            return values.ToArray();
        }

        public override string ToString() => IsSpread ? $"...{Value}" : Value.ToString() ?? "";
    }

    /// <summary>What <c>...value</c> gives, as in JavaScript.</summary>
    public static class Spread
    {
        /// <summary>
        /// The items a spread in a call or array literal inserts: a list's elements, a string's characters (as
        /// one-character strings), a Set's values, or a Map's <c>[key, value]</c> pairs. Anything else isn't iterable,
        /// which is a <c>TypeError</c>.
        /// </summary>
        public static IEnumerable<IValue> Items(IValue value, object source, string use = "spread") => value switch
        {
            ListValue list => list.Items.ToArray(),
            StringValue text => text.Value.Select(character => (IValue)new StringValue(character.ToString())).ToArray(),
            CharacterValue character => new IValue[] { new StringValue(character.Value.ToString()) },
            SetValue set => set.Items.ToArray(),
            MapValue map => map.Entries.Select(entry => (IValue)new ListValue(new[] { entry.Key, entry.Value })).ToArray(),
            _ => throw new ScriptException(new ErrorValue("TypeError", $"{source} is not iterable, so it can't be {use}")),
        };

        /// <summary>
        /// The properties a spread in an object literal copies: an object's or error's own properties, or a list's or
        /// string's elements under their indexes. Anything else, including <c>null</c>, <c>undefined</c>, Maps and
        /// Sets, has none, so copies nothing.
        /// </summary>
        public static IEnumerable<KeyValuePair<IValue, IValue>> Properties(IValue value) => value switch
        {
            ObjectValue obj => obj.OwnProperties.ToArray(),
            ErrorValue error => error.OwnProperties.ToArray(),
            ListValue list => list.Items.Select((item, index) => new KeyValuePair<IValue, IValue>(new IntegerValue(index), item)).ToArray(),
            StringValue text => text.Value.Select((character, index) =>
                new KeyValuePair<IValue, IValue>(new IntegerValue(index), new StringValue(character.ToString()))).ToArray(),
            _ => Array.Empty<KeyValuePair<IValue, IValue>>(),
        };
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Initialisers
{
    /// <summary>An array literal: <c>[1, "two", x + 3]</c>, <c>[]</c>. A trailing comma is allowed, and an item can be a spread, <c>[...a, ...b]</c>. Evaluates to a new <see cref="ListValue"/>.</summary>
    public class ArrayInitialiser : IFactor
    {
        [Nonterminal]
        public ArrayInitialiser([Literal("[")] Token leftBracket, [Separator(",")] IEnumerable<Element> items, [Literal("]")] Token rightBracket)
        {
            Items = items.ToArray();
        }

        [Nonterminal]
        public ArrayInitialiser([Literal("[")] Token leftBracket, [Separator(",")] IEnumerable<Element> items, [Literal(",")] Token trailingComma, [Literal("]")] Token rightBracket)
        {
            Items = items.ToArray();
        }

        [Nonterminal]
        public ArrayInitialiser([Literal("[")] Token leftBracket, [Literal("]")] Token rightBracket)
        {
            Items = Array.Empty<Element>();
        }

        public IReadOnlyList<Element> Items { get; }

        public IValue Resolve(Context context) => new ListValue(Element.ResolveAll(Items, context));

        public override string ToString() => $"[{string.Join(", ", Items)}]";
    }
}

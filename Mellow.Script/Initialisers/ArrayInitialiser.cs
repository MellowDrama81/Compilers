using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script.Initialisers
{
    /// <summary>An array literal: <c>[1, "two", x + 3]</c>, <c>[]</c>. A trailing comma is allowed. Evaluates to a new <see cref="ListValue"/>.</summary>
    public class ArrayInitialiser : IFactor
    {
        [Nonterminal]
        public ArrayInitialiser([Literal("[")] Token leftBracket, [Separator(",")] IEnumerable<IResolvable> items, [Literal("]")] Token rightBracket)
        {
            Items = items.ToArray();
        }

        [Nonterminal]
        public ArrayInitialiser([Literal("[")] Token leftBracket, [Separator(",")] IEnumerable<IResolvable> items, [Literal(",")] Token trailingComma, [Literal("]")] Token rightBracket)
        {
            Items = items.ToArray();
        }

        [Nonterminal]
        public ArrayInitialiser([Literal("[")] Token leftBracket, [Literal("]")] Token rightBracket)
        {
            Items = Array.Empty<IResolvable>();
        }

        public IReadOnlyList<IResolvable> Items { get; }

        public IValue Resolve(Context context) => new ListValue(Items.Select(item => item.Resolve(context)).ToArray());

        public override string ToString() => $"[{string.Join(", ", Items)}]";
    }
}

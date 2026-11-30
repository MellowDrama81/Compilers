using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary><c>return value</c> or a bare <c>return</c>.</summary>
    public class Return : IExecutable
    {
        // Whitespace or a comment after the keyword is required, so "returnValue" isn't read as "return Value".
        [Nonterminal]
        public Return([Literal("return")] Token keyword, [Pattern(typeof(Patterns.Gap))] Token gap, IResolvable source)
        {
            Keyword = keyword;
            Source = source;
        }

        [Nonterminal]
        public Return([Literal("return")] Token keyword)
        {
            Keyword = keyword;
        }

        public Token Keyword { get; }
        public IResolvable? Source { get; }

        public void Execute(Context context)
        {
            context.Return = Source?.Resolve(context) ?? UndefinedValue.Instance;
        }
    }
}

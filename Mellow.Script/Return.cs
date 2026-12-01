using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary><c>return value</c> or a bare <c>return</c>.</summary>
    public class Return : IExecutable
    {
        [Nonterminal]
        public Return([Keyword("return")] Token keyword, IExpression source)
        {
            Keyword = keyword;
            Source = source;
        }

        [Nonterminal]
        public Return([Keyword("return")] Token keyword)
        {
            Keyword = keyword;
        }

        public Token Keyword { get; }
        public IExpression? Source { get; }

        public void Execute(Context context)
        {
            context.Return = Source?.Resolve(context) ?? UndefinedValue.Instance;
        }
    }
}

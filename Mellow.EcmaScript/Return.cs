using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary><c>return value</c> or a bare <c>return</c>.</summary>
    public class Return : IExecutable
    {
        [Nonterminal]
        public Return([Keyword("return")] Token keyword, [SameLine] IExpression source)
        {
            Keyword = keyword;
            Source = source;
        }

        [Nonterminal]
        public Return([Keyword("return")] Token keyword)
        {
            Keyword = keyword;
        }

        /// <summary>A return made by the interpreter, for the value <c>eval</c> gives.</summary>
        internal Return(IExpression source)
        {
            Keyword = null!;
            Source = source;
        }

        public Token Keyword { get; }
        public IExpression? Source { get; }

        public void Execute(Context context)
        {
            context.Return = Source?.Resolve(context) ?? UndefinedValue.Instance;
        }
    }
}

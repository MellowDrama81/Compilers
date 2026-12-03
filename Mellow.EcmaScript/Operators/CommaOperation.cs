using Mellow.Compilers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Operators
{
    /// <summary>
    /// The comma operator, <c>a, b</c>: evaluates both, left first, and gives the right. Left-associative and the
    /// loosest operator of all, so <c>x = 1, 2</c> is <c>(x = 1), 2</c>.
    /// </summary>
    public class CommaOperation : IExpression
    {
        [Nonterminal]
        public CommaOperation(IExpression left, [Literal(",")] Token op, IResolvable right)
        {
            Left = left;
            Op = op;
            Right = right;
        }

        public IExpression Left { get; }
        public Token Op { get; }
        public IResolvable Right { get; }

        public IValue Resolve(Context context)
        {
            Left.Resolve(context);
            return Right.Resolve(context);
        }

        public override string ToString() => $"{Left}, {Right}";
    }
}

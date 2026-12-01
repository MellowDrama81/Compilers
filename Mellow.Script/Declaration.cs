using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// <c>var a;</c>, <c>var a = 1, b;</c> or <c>var [x, y] = pair, {z} = obj;</c>: declares each name in turn, giving it
    /// its initialiser's value, or <c>undefined</c> if it has none.
    /// </summary>
    /// <remarks>
    /// A statement rather than an expression, so that in <c>var a = 1, b = 2</c> the comma separates declarators and
    /// isn't read as the comma operator.
    /// </remarks>
    public class VariableDeclaration : IExecutable
    {
        [Nonterminal]
        public VariableDeclaration([Keyword("var")] Token var, [Separator(",")] IEnumerable<VariableDeclarator> declarators)
        {
            Var = var;
            Declarators = declarators.ToArray();
        }

        public Token Var { get; }
        public IReadOnlyList<VariableDeclarator> Declarators { get; }

        public void Execute(Context context)
        {
            foreach (VariableDeclarator declarator in Declarators)
                declarator.Declare(context);
        }

        public override string ToString() => $"var {string.Join(", ", Declarators)}";
    }

    /// <summary>One name or pattern in a <see cref="VariableDeclaration"/>, with its initialiser. A pattern must have one.</summary>
    public class VariableDeclarator : ISourceNode
    {
        [Nonterminal]
        public VariableDeclarator(BindingName name)
        {
            Target = name;
        }

        [Nonterminal]
        public VariableDeclarator(IBindingTarget target, [Literal("=")] Token equals, IResolvable value)
        {
            Target = target;
            Value = value;
        }

        public IBindingTarget Target { get; }
        public IResolvable? Value { get; }

        /// <summary>Evaluates the initialiser, then declares the name (or the pattern's names) with its value.</summary>
        public void Declare(Context context) => Target.Bind(context, Value?.Resolve(context) ?? UndefinedValue.Instance);

        public override string ToString() => Value is null ? $"{Target}" : $"{Target} = {Value}";
    }
}

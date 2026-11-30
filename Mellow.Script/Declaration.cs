using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// <c>var name</c>. Usually the left side of an assignment: <c>var name = value</c>.
    /// </summary>
    public class Declaration : IResolvable, IAssignable
    {
        // Whitespace or a comment after the keyword is required, so "variable" isn't read as "var iable".
        [Nonterminal]
        public Declaration([Literal("var")] Token var, [Pattern(typeof(Patterns.Gap))] Token gap, Token<Patterns.Identifier> name)
        {
            Var = var;
            Name = name;
        }

        public Token Var { get; }
        public Token Name { get; }

        public void Assign(Context context, IValue value)
        {
            context.Add(Name.Value, value);
        }

        public IValue Resolve(Context context)
        {
            IValue value = UndefinedValue.Instance;
            context.Add(Name.Value, value);
            return value;
        }

        public override string ToString() => $"var {Name.Value}";
    }
}

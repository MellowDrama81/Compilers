using Mellow.Compilers;
using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>Which keyword declared a variable.</summary>
    public enum DeclarationKind
    {
        /// <summary><c>var</c>: in this language, scoped to its block like <c>let</c>, and usable only after it runs.</summary>
        Var,
        /// <summary><c>let</c>: scoped to its block, with a temporal dead zone before it runs.</summary>
        Let,
        /// <summary><c>const</c>: like <c>let</c>, but must be initialised and can't be assigned again.</summary>
        Const,
    }

    /// <summary>
    /// <c>var a;</c>, <c>let a = 1, b;</c>, <c>const [x, y] = pair, {z} = obj;</c>: declares each name in turn, giving it
    /// its initialiser's value, or <c>undefined</c> if it has none. A <c>const</c> needs an initialiser for every name.
    /// </summary>
    /// <remarks>
    /// <para>A statement rather than an expression, so that in <c>var a = 1, b = 2</c> the comma separates declarators
    /// and isn't read as the comma operator.</para>
    /// <para>Every kind is scoped to the enclosing block. <c>let</c> and <c>const</c> names are also declared, but left
    /// uninitialised, as the block starts (see <see cref="Context.Hoist"/>), so a closure in the block can refer to one
    /// declared further down, and using one before its declaration runs is a <c>ReferenceError</c> rather than a read of
    /// an outer variable of the same name.</para>
    /// </remarks>
    /// <remarks>
    /// There's a subclass for each keyword, <see cref="VarDeclaration"/>, <see cref="LetDeclaration"/> and
    /// <see cref="ConstDeclaration"/>, since their rules would otherwise be constructors with the same signature.
    /// </remarks>
    public abstract class VariableDeclaration : IExecutable
    {
        protected VariableDeclaration(Token keyword, DeclarationKind kind, IEnumerable<VariableDeclarator> declarators)
        {
            Keyword = keyword;
            Kind = kind;
            Declarators = declarators.ToArray();
        }

        public Token Keyword { get; }
        public DeclarationKind Kind { get; }
        public IReadOnlyList<VariableDeclarator> Declarators { get; }

        /// <summary>Whether this is <c>let</c> or <c>const</c>, whose names are hoisted into a temporal dead zone.</summary>
        public bool IsLexical => Kind != DeclarationKind.Var;

        /// <summary>Every name declared, in order.</summary>
        public IEnumerable<string> Names => Declarators.SelectMany(declarator => declarator.Target.Names);

        public void Execute(Context context)
        {
            foreach (VariableDeclarator declarator in Declarators)
                declarator.Declare(context, Kind);
        }

        public override string ToString() => $"{Kind.ToString().ToLowerInvariant()} {string.Join(", ", Declarators)}";

        /// <summary>
        /// The <c>let</c>, <c>const</c> and <c>class</c> names declared directly in <paramref name="statements"/>, which a block hoists
        /// into its scope before running them.
        /// </summary>
        internal static string[] LexicalNames(IEnumerable<IBlock> statements) => statements
            .SelectMany(statement => statement switch
            {
                Statement { Body: VariableDeclaration { IsLexical: true } declaration } => declaration.Names,
                // A class declaration is like let: its name is in its temporal dead zone until the class is defined.
                ClassDeclaration declaration => new[] { declaration.Name },
                ExportDeclaration { Declaration: VariableDeclaration { IsLexical: true } or ClassDeclaration } export => export.Names,
                ExportDefault { Declaration: ClassDeclaration declaration } => new[] { declaration.Name },
                _ => Enumerable.Empty<string>(),
            })
            .ToArray();

        /// <summary>Hoists <paramref name="names"/> into <paramref name="context"/> (see <see cref="Context.Hoist"/>).</summary>
        internal static void Hoist(Context context, string[] names)
        {
            foreach (string name in names) context.Hoist(name);
        }
    }

    /// <summary><c>var a = 1, b;</c></summary>
    public class VarDeclaration : VariableDeclaration
    {
        [Nonterminal]
        public VarDeclaration([Keyword("var")] Token keyword, [Separator(",")] IEnumerable<VariableDeclarator> declarators)
            : base(keyword, DeclarationKind.Var, declarators) { }
    }

    /// <summary><c>let a = 1, b;</c></summary>
    public class LetDeclaration : VariableDeclaration
    {
        [Nonterminal]
        public LetDeclaration([Keyword("let")] Token keyword, [Separator(",")] IEnumerable<VariableDeclarator> declarators)
            : base(keyword, DeclarationKind.Let, declarators) { }
    }

    /// <summary><c>const a = 1, [b, c] = pair;</c>: every name needs an initialiser.</summary>
    public class ConstDeclaration : VariableDeclaration
    {
        [Nonterminal]
        public ConstDeclaration([Keyword("const")] Token keyword, [Separator(",")] IEnumerable<ConstantDeclarator> declarators)
            : base(keyword, DeclarationKind.Const, declarators.Select(declarator => declarator.Declarator)) { }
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

        internal VariableDeclarator(IBindingTarget target, IResolvable value)
        {
            Target = target;
            Value = value;
        }

        public IBindingTarget Target { get; }
        public IResolvable? Value { get; }

        /// <summary>
        /// Evaluates the initialiser, then declares the name (or the pattern's names) with its value. For <c>const</c>,
        /// the names are then made read-only.
        /// </summary>
        public void Declare(Context context, DeclarationKind kind = DeclarationKind.Var)
        {
            // An anonymous function or class takes the name it's declared with: const f = () => 1 gives f.name "f".
            IValue value = Value is INamedDefinition definition && Target is BindingName binding
                ? definition.Resolve(context, binding.Name)
                : Value?.Resolve(context) ?? UndefinedValue.Instance;
            Target.Bind(context, value);
            if (kind == DeclarationKind.Const)
                foreach (string name in Target.Names) context.MakeConstant(name);
        }

        public override string ToString() => Value is null ? $"{Target}" : $"{Target} = {Value}";
    }

    /// <summary>A declarator in a <c>const</c> declaration, which, unlike the others, must have an initialiser.</summary>
    public class ConstantDeclarator : ISourceNode
    {
        [Nonterminal]
        public ConstantDeclarator(IBindingTarget target, [Literal("=")] Token equals, IResolvable value)
        {
            Declarator = new VariableDeclarator(target, value);
        }

        public VariableDeclarator Declarator { get; }

        public override string ToString() => Declarator.ToString();
    }
}

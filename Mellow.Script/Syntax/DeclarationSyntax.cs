using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal sealed class VariableDeclarationSyntax : IScriptStatementSyntax, IModuleDeclarationSyntax
{
    [Nonterminal]
    public VariableDeclarationSyntax([Terminal("variable-statement-start")] Token start,
        DeclarationHeadSyntax declaration, [Terminal("semicolon")] Token end)
    {
        Keyword = declaration.Keyword;
        Declarations = declaration.Declarations;
    }

    public Token Keyword { get; }
    public IReadOnlyList<DeclaratorSyntax> Declarations { get; }
    public IEnumerable<Token> BoundNames => Declarations.SelectMany(item => item.Binding.Identifiers);
}

internal sealed class DeclarationHeadSyntax
{
    [Nonterminal]
    public DeclarationHeadSyntax([Terminal("declaration-kind")] Token keyword, DeclaratorListSyntax list)
    {
        Keyword = keyword;
        List<DeclaratorSyntax> declarations = new();
        for (DeclaratorListSyntax? node = list; node is not null; node = node.Previous)
            declarations.Add(node.Last);
        declarations.Reverse();

        bool lexical = keyword.Value != "var";
        bool strict = (keyword.Flags & TokenFlags.StrictContext) != 0;
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (DeclaratorSyntax declaration in declarations)
        {
            if (declaration.Initializer is null &&
                (keyword.Value == "const" || declaration.Binding.Pattern is not IdentifierSyntax))
                throw new EarlySyntaxError("This declaration requires an initializer", declaration.Binding.Pattern.Start,
                    declaration.Binding.Pattern.End);

            foreach (Token identifier in declaration.Binding.Identifiers)
            {
                if (strict) SyntaxDirectives.RequireStrictBinding(identifier);
                if (lexical && (!names.Add(identifier.Value!) || identifier.Value == "let"))
                    throw new EarlySyntaxError("Invalid lexical declaration name", identifier.Start, identifier.End);
            }
        }
        Declarations = declarations.ToArray();
    }

    public Token Keyword { get; }
    public IReadOnlyList<DeclaratorSyntax> Declarations { get; }
}

internal sealed class DeclaratorListSyntax
{
    [Nonterminal]
    public DeclaratorListSyntax(DeclaratorSyntax declaration) => Last = declaration;

    [Nonterminal]
    public DeclaratorListSyntax(DeclaratorListSyntax previous, [Terminal(",")] Token comma, DeclaratorSyntax declaration)
    {
        Previous = previous;
        Last = declaration;
    }

    public DeclaratorListSyntax? Previous { get; }
    public DeclaratorSyntax Last { get; }
}

internal sealed class DeclaratorSyntax
{
    [Nonterminal]
    public DeclaratorSyntax(BindingSyntax binding) => Binding = binding;

    [Nonterminal]
    public DeclaratorSyntax(BindingSyntax binding, [Terminal("=")] Token equals, IAssignmentSyntax initializer)
    {
        Binding = binding;
        Initializer = initializer;
    }

    public BindingSyntax Binding { get; }
    public IAssignmentSyntax? Initializer { get; }
}

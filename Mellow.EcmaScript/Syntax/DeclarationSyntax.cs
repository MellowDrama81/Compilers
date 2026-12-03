using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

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
    public DeclarationHeadSyntax([Terminal("declaration-kind")] Token keyword, SeparatedTokens<DeclaratorSyntax, CommaSyntax> list)
    {
        Keyword = keyword;
        DeclaratorSyntax[] declarations = list.ToArray();
        HashSet<string>? names = DeclarationValidation.CreateLexicalNameSet(keyword);
        foreach (DeclaratorSyntax declaration in declarations)
        {
            if (declaration.Initializer is null &&
                (keyword.Value == "const" || declaration.Binding.Pattern is not IdentifierSyntax))
                throw new EarlySyntaxError("This declaration requires an initializer", declaration.Binding.Pattern.Start,
                    declaration.Binding.Pattern.End);

            DeclarationValidation.ValidateBindingNames(keyword, declaration.Binding, names);
        }
        Declarations = declarations;
    }

    public Token Keyword { get; }
    public IReadOnlyList<DeclaratorSyntax> Declarations { get; }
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

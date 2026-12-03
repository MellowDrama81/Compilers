using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal sealed class ModuleImportSyntax : IModuleItemSyntax
{
    [Nonterminal]
    public ModuleImportSyntax([Terminal("import")] Token keyword, ModuleRequestSyntax request,
        [Terminal("semicolon")] Token end) : this(keyword, null, request, end) { }

    [Nonterminal]
    public ModuleImportSyntax([Terminal("import")] Token keyword, ImportClauseSyntax clause,
        [Terminal("from")] Token from, ModuleRequestSyntax request, [Terminal("semicolon")] Token end)
        : this(keyword, clause, request, end) { }

    private ModuleImportSyntax(Token keyword, ImportClauseSyntax? clause, ModuleRequestSyntax request, Token end)
    {
        Start = keyword.Start;
        End = end.End;
        Request = request;
        Bindings = clause?.Bindings ?? [];
    }

    public Token Specifier => Request.Specifier;
    public ModuleRequestSyntax Request { get; }
    public IReadOnlyList<ModuleImportBinding> Bindings { get; }
    public int Start { get; }
    public int End { get; }
}

internal readonly record struct ModuleImportBinding(Token LocalName, Token? SourceName = null, bool IsNamespace = false);

internal sealed class ImportClauseSyntax
{
    [Nonterminal]
    public ImportClauseSyntax(ImportedBindingSyntax defaultBinding) => Bindings = [new(defaultBinding.Name)];

    [Nonterminal]
    public ImportClauseSyntax(ImportTailSyntax tail) => Bindings = tail.Bindings;

    [Nonterminal]
    public ImportClauseSyntax(ImportedBindingSyntax defaultBinding, [Terminal(",")] Token comma, ImportTailSyntax tail)
        => Bindings = [new(defaultBinding.Name), .. tail.Bindings];

    public IReadOnlyList<ModuleImportBinding> Bindings { get; }
}

internal sealed class ImportTailSyntax
{
    [Nonterminal]
    public ImportTailSyntax([Terminal("*")] Token star, [Terminal("as")] Token alias, ImportedBindingSyntax name)
        => Bindings = [new(name.Name, IsNamespace: true)];

    [Nonterminal]
    public ImportTailSyntax(BracedModuleListSyntax<ImportSpecifierSyntax> list)
        => Bindings = list.Items.Select(item => item.Binding).ToArray();

    public IReadOnlyList<ModuleImportBinding> Bindings { get; }
}

internal sealed class ImportedBindingSyntax
{
    [Nonterminal]
    public ImportedBindingSyntax([Terminal("identifier")] Token name)
    {
        SyntaxDirectives.RequireStrictBinding(name);
        Name = name;
    }

    public Token Name { get; }
}

internal sealed class ImportSpecifierSyntax
{
    [Nonterminal]
    public ImportSpecifierSyntax(ImportedBindingSyntax name) => Binding = new(name.Name, name.Name);

    [Nonterminal]
    public ImportSpecifierSyntax(ModuleExportNameSyntax imported, [Terminal("as")] Token alias, ImportedBindingSyntax local)
        => Binding = new(local.Name, imported.Name);

    public ModuleImportBinding Binding { get; }
}

internal sealed class ModuleExportSyntax : IModuleItemSyntax
{
    [Nonterminal]
    public ModuleExportSyntax([Terminal("export")] Token keyword, BracedModuleListSyntax<ExportSpecifierSyntax> list,
        [Terminal("semicolon")] Token end)
    {
        Specifiers = list.Items;
        foreach (ExportSpecifierSyntax specifier in Specifiers)
        {
            Token name = specifier.LocalName;
            if (name.Kind != TokenKind.Identifier || EcmaTerminals.IsReserved(name.Value) ||
                EcmaTerminals.IsStrictReserved(name.Value) || name.Value == "await")
                throw new EarlySyntaxError("Expected a local export binding", name.Start, name.End);
        }
        ExportedNames = Specifiers.Select(item => item.ExportedName).ToArray();
    }

    [Nonterminal]
    public ModuleExportSyntax([Terminal("export")] Token keyword, ExportFromSyntax clause, [Terminal("from")] Token from,
        ModuleRequestSyntax request, [Terminal("semicolon")] Token end)
    {
        Specifiers = clause.Specifiers;
        ExportAll = clause.ExportAll;
        Request = request;
        ExportedNames = clause.ExportedNames;
    }

    [Nonterminal]
    public ModuleExportSyntax([Terminal("export")] Token keyword, IModuleDeclarationSyntax declaration)
    {
        Declaration = declaration;
        ExportedNames = declaration.BoundNames.ToArray();
    }

    [Nonterminal]
    public ModuleExportSyntax([Terminal("export")] Token keyword, [Terminal("default")] Token defaultKeyword,
        IDefaultExportDeclarationSyntax declaration)
    {
        DefaultDeclaration = declaration;
        ExportedNames = [defaultKeyword];
    }

    [Nonterminal]
    public ModuleExportSyntax([Terminal("export")] Token keyword, [Terminal("default")] Token defaultKeyword,
        [Terminal("export-default-expression-start")] Token guard, IAssignmentSyntax value, [Terminal("semicolon")] Token end)
    {
        DefaultValue = value;
        ExportedNames = [defaultKeyword];
    }

    public IModuleDeclarationSyntax? Declaration { get; }
    public IDefaultExportDeclarationSyntax? DefaultDeclaration { get; }
    public IAssignmentSyntax? DefaultValue { get; }
    public ModuleRequestSyntax? Request { get; }
    public bool ExportAll { get; }
    public IReadOnlyList<ExportSpecifierSyntax> Specifiers { get; } = [];
    public IReadOnlyList<Token> ExportedNames { get; }
}

internal sealed class ExportFromSyntax
{
    [Nonterminal]
    public ExportFromSyntax([Terminal("*")] Token star) => ExportAll = true;

    [Nonterminal]
    public ExportFromSyntax([Terminal("*")] Token star, [Terminal("as")] Token alias, ModuleExportNameSyntax name)
    {
        ExportAll = true;
        ExportedNames = [name.Name];
    }

    [Nonterminal]
    public ExportFromSyntax(BracedModuleListSyntax<ExportSpecifierSyntax> list)
    {
        Specifiers = list.Items;
        ExportedNames = Specifiers.Select(item => item.ExportedName).ToArray();
    }

    public bool ExportAll { get; }
    public IReadOnlyList<ExportSpecifierSyntax> Specifiers { get; } = [];
    public IReadOnlyList<Token> ExportedNames { get; } = [];
}

internal sealed class ExportSpecifierSyntax
{
    [Nonterminal]
    public ExportSpecifierSyntax(ModuleExportNameSyntax name) => LocalName = ExportedName = name.Name;

    [Nonterminal]
    public ExportSpecifierSyntax(ModuleExportNameSyntax local, [Terminal("as")] Token alias, ModuleExportNameSyntax exported)
    {
        LocalName = local.Name;
        ExportedName = exported.Name;
    }

    public Token LocalName { get; }
    public Token ExportedName { get; }
}

internal sealed class ModuleExportNameSyntax
{
    [Nonterminal]
    public ModuleExportNameSyntax([Terminal("module-name")] Token name)
    {
        if (name.Kind == TokenKind.String)
        {
            string text = name.Value!;
            for (int index = 0; index < text.Length; index++)
            {
                if (!char.IsSurrogate(text[index])) continue;
                if (!char.IsSurrogatePair(text, index))
                    throw new EarlySyntaxError("Module export name contains a lone surrogate", name.Start, name.End);
                index++;
            }
        }
        Name = name;
    }

    public Token Name { get; }
}

internal sealed class ModuleRequestSyntax
{
    [Nonterminal]
    public ModuleRequestSyntax([Terminal("String")] Token specifier) => Specifier = specifier;

    [Nonterminal]
    public ModuleRequestSyntax([Terminal("String")] Token specifier, [Terminal("with")] Token keyword,
        BracedModuleListSyntax<ModuleAttributeSyntax> attributes) : this(specifier)
    {
        Attributes = attributes.Items;
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (ModuleAttributeSyntax attribute in Attributes)
            if (!keys.Add(attribute.Key.Value!))
                throw new EarlySyntaxError("Duplicate import attribute", attribute.Key.Start, attribute.Key.End);
    }

    public Token Specifier { get; }
    public IReadOnlyList<ModuleAttributeSyntax> Attributes { get; } = [];
}

internal sealed class ModuleAttributeSyntax
{
    [Nonterminal]
    public ModuleAttributeSyntax([Terminal("module-name")] Token key, [Terminal(":")] Token colon,
        [Terminal("String")] Token value)
    {
        Key = key;
        Value = value;
    }

    public Token Key { get; }
    public Token Value { get; }
}

internal sealed class BracedModuleListSyntax<T> where T : class
{
    [Nonterminal]
    public BracedModuleListSyntax([Terminal("{")] Token open, [Terminal("}")] Token close) => Items = [];

    [Nonterminal]
    public BracedModuleListSyntax([Terminal("{")] Token open, ModuleListSyntax<T> list, [Terminal("}")] Token close)
        => Items = list.ToArray();

    [Nonterminal]
    public BracedModuleListSyntax([Terminal("{")] Token open, ModuleListSyntax<T> list, [Terminal(",")] Token comma,
        [Terminal("}")] Token close) => Items = list.ToArray();

    public IReadOnlyList<T> Items { get; }
}

internal sealed class ModuleListSyntax<T> where T : class
{
    [Nonterminal]
    public ModuleListSyntax(T last) => Last = last;

    [Nonterminal]
    public ModuleListSyntax(ModuleListSyntax<T> previous, [Terminal(",")] Token comma, T last)
    {
        Previous = previous;
        Last = last;
    }

    private ModuleListSyntax<T>? Previous { get; }
    private T Last { get; }

    public T[] ToArray()
    {
        List<T> items = new();
        for (ModuleListSyntax<T>? node = this; node is not null; node = node.Previous) items.Add(node.Last);
        items.Reverse();
        return items.ToArray();
    }
}

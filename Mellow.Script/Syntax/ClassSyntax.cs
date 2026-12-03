using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal sealed class ClassDeclarationSyntax : IScriptStatementSyntax, IModuleDeclarationSyntax
{
    [Nonterminal]
    public ClassDeclarationSyntax([Terminal("class")] Token keyword,
        [GrammarContext(Enable = (int)GrammarFlags.Strict)] [Terminal("identifier")] Token name,
        [GrammarContext(Enable = (int)GrammarFlags.Strict)] ClassTailSyntax definition)
    {
        SyntaxDirectives.RequireStrictBinding(name);
        Name = name;
        Definition = definition;
    }

    public Token Name { get; }
    public IEnumerable<Token> BoundNames => [Name];
    public ClassTailSyntax Definition { get; }
}

internal sealed class ClassExpressionSyntax : IMemberExpressionSyntax, IDefaultExportDeclarationSyntax
{
    [Nonterminal]
    public ClassExpressionSyntax([Terminal("class")] Token keyword,
        [GrammarContext(Enable = (int)GrammarFlags.Strict)] ClassTailSyntax definition)
        : this(keyword, null, definition) { }

    [Nonterminal]
    public ClassExpressionSyntax([Terminal("class")] Token keyword,
        [GrammarContext(Enable = (int)GrammarFlags.Strict)] [Terminal("identifier")] Token name,
        [GrammarContext(Enable = (int)GrammarFlags.Strict)] ClassTailSyntax definition)
        : this(keyword, (Token?)name, definition) { }

    private ClassExpressionSyntax(Token keyword, Token? name, ClassTailSyntax definition)
    {
        if (name is Token binding) SyntaxDirectives.RequireStrictBinding(binding);
        Start = keyword.Start;
        Name = name;
        Definition = definition;
    }

    public int Start { get; }
    public int End => Definition.Body.End;
    public Token? Name { get; }
    public ClassTailSyntax Definition { get; }
}

internal sealed class ClassTailSyntax
{
    [Nonterminal]
    public ClassTailSyntax(ClassBodySyntax body) => Body = body;

    [Nonterminal]
    public ClassTailSyntax([Terminal("extends")] Token keyword, ICallSyntax heritage, ClassBodySyntax body)
    {
        Heritage = heritage;
        Body = body;
    }

    public ICallSyntax? Heritage { get; }
    public ClassBodySyntax Body { get; }
}

internal interface IClassElementSyntax;
internal interface IClassNamedElementSyntax : IClassElementSyntax
{
    ClassElementNameSyntax Name { get; }
}

internal sealed class ClassBodySyntax
{
    [Nonterminal]
    public ClassBodySyntax([Terminal("{")] Token open, ClassElementsSyntax elements, [Terminal("}")] Token close)
    {
        End = close.End;
        List<IClassElementSyntax> entries = new();
        for (ClassElementsSyntax? node = elements; node?.Last is IClassElementSyntax item; node = node.Previous)
            entries.Add(item);
        entries.Reverse();
        Elements = entries.ToArray();

        Dictionary<string, (bool Static, bool Getter, bool Setter)> privateNames = new(StringComparer.Ordinal);
        bool hasConstructor = false;
        foreach (IClassElementSyntax element in Elements)
        {
            bool isStatic = element is StaticClassElementSyntax;
            IClassNamedElementSyntax? named = (element as StaticClassElementSyntax)?.Element ?? element as IClassNamedElementSyntax;
            if (named is null) continue;
            if (named.Name.PrivateName is Token privateName)
            {
                string name = privateName.Value!;
                bool getter = named is ClassMethodSyntax { Accessor.Value: "get" };
                bool setter = named is ClassMethodSyntax { Accessor.Value: "set" };
                if (privateNames.TryGetValue(name, out var prior))
                {
                    bool pair = isStatic == prior.Static &&
                        (getter && prior.Setter && !prior.Getter || setter && prior.Getter && !prior.Setter);
                    if (!pair) throw new EarlySyntaxError("Duplicate private name", privateName.Start, privateName.End);
                    getter |= prior.Getter;
                    setter |= prior.Setter;
                }
                privateNames[name] = (isStatic, getter, setter);
                continue;
            }

            Token? property = named.Name.Property?.Name;
            if (isStatic && property is { Value: "prototype" })
                throw new EarlySyntaxError("A static class member cannot be named 'prototype'", property.Value.Start, property.Value.End);
            if (property is not Token { Value: "constructor" } constructor) continue;
            if (named is ClassFieldSyntax)
                throw new EarlySyntaxError("A class field cannot be named 'constructor'", constructor.Start, constructor.End);
            if (isStatic) continue;
            if (hasConstructor || named is ClassMethodSyntax { IsOrdinary: false })
                throw new EarlySyntaxError("Invalid class constructor declaration", constructor.Start, constructor.End);
            hasConstructor = true;
        }
        PrivateNames = new HashSet<string>(privateNames.Keys, StringComparer.Ordinal);
    }

    public IReadOnlyList<IClassElementSyntax> Elements { get; }
    public IReadOnlySet<string> PrivateNames { get; }
    public int End { get; }
}

internal sealed class ClassElementsSyntax
{
    [Nonterminal]
    public ClassElementsSyntax() { }

    [Nonterminal]
    public ClassElementsSyntax(ClassElementsSyntax previous, IClassElementSyntax element)
    {
        Previous = previous;
        Last = element;
    }

    public ClassElementsSyntax? Previous { get; }
    public IClassElementSyntax? Last { get; }
}

internal sealed class EmptyClassElementSyntax : IClassElementSyntax
{
    [Nonterminal]
    public EmptyClassElementSyntax([Terminal(";")] Token semicolon) { }
}

internal sealed class StaticClassElementSyntax : IClassElementSyntax
{
    [Nonterminal]
    public StaticClassElementSyntax([Terminal("static")] Token keyword, IClassNamedElementSyntax element) => Element = element;

    public IClassNamedElementSyntax Element { get; }
}

internal sealed class ClassElementNameSyntax
{
    [Nonterminal]
    public ClassElementNameSyntax(PropertyNameSyntax property) => Property = property;

    [Nonterminal]
    public ClassElementNameSyntax([Terminal("PrivateIdentifier")] Token privateName)
    {
        if (privateName.Value == "constructor")
            throw new EarlySyntaxError("A private member cannot be named '#constructor'", privateName.Start, privateName.End);
        PrivateName = privateName;
    }

    public Token? PrivateName { get; }
    public PropertyNameSyntax? Property { get; }
}

internal sealed class ClassFieldSyntax : IClassNamedElementSyntax
{
    [Nonterminal]
    public ClassFieldSyntax(ClassElementNameSyntax name, [Terminal("semicolon")] Token end) => Name = name;

    [Nonterminal]
    public ClassFieldSyntax(ClassElementNameSyntax name, [Terminal("=")] Token equals,
        [GrammarContext(Enable = (int)(GrammarFlags.NewTarget | GrammarFlags.SuperProperty),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        IAssignmentSyntax initializer, [Terminal("semicolon")] Token end)
    {
        Name = name;
        Initializer = initializer;
    }

    public ClassElementNameSyntax Name { get; }
    public IAssignmentSyntax? Initializer { get; }
}

internal sealed class ClassMethodSyntax : IClassNamedElementSyntax
{
    [Nonterminal]
    public ClassMethodSyntax(ResumableMethodSyntax<ClassElementNameSyntax> method)
    {
        Name = method.Name;
        Parameters = method.Parameters;
        Body = method.Body;
        Flavor = method.Flavor;
    }

    [Nonterminal]
    public ClassMethodSyntax(ClassElementNameSyntax name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)GrammarFlags.FunctionReferences, Disable = (int)GrammarFlags.FunctionOperators)]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.FunctionReferences, Disable = (int)GrammarFlags.FunctionOperators)]
        FunctionBodySyntax body) : this(name, null, open, parameters, body) { }

    [Nonterminal]
    public ClassMethodSyntax([Terminal("method-accessor")] Token accessor, ClassElementNameSyntax name,
        [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)GrammarFlags.FunctionReferences, Disable = (int)GrammarFlags.FunctionOperators)]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)GrammarFlags.FunctionReferences, Disable = (int)GrammarFlags.FunctionOperators)]
        FunctionBodySyntax body) : this(name, accessor, open, parameters, body) { }

    private ClassMethodSyntax(ClassElementNameSyntax name, Token? accessor, Token open,
        FormalParametersSyntax parameters, FunctionBodySyntax body)
    {
        Name = name;
        Accessor = accessor;
        Parameters = parameters;
        Body = body;
        SyntaxDirectives.ValidateAccessorParameters(accessor, open, parameters, body);
        SyntaxDirectives.ValidateFunction(open, null, parameters, body.Statements, unique: true);
    }

    public ClassElementNameSyntax Name { get; }
    public Token? Accessor { get; }
    public FunctionFlavor Flavor { get; }
    public bool IsOrdinary => Accessor is null && Flavor == FunctionFlavor.Ordinary;
    public FormalParametersSyntax Parameters { get; }
    public FunctionBodySyntax Body { get; }
}

internal sealed class ClassStaticBlockSyntax : IClassElementSyntax
{
    [Nonterminal]
    public ClassStaticBlockSyntax([Terminal("static")] Token keyword, [Terminal("{")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.NewTarget | GrammarFlags.SuperProperty | GrammarFlags.AwaitReserved),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        StatementListSyntax<IScriptStatementSyntax> statements, [Terminal("}")] Token close)
    {
        Statements = statements;
        DeclarationValidation.Validate(statements.ToArray(), functionsAreLexical: false, allowDuplicateFunctions: false);
    }

    public StatementListSyntax<IScriptStatementSyntax> Statements { get; }
}

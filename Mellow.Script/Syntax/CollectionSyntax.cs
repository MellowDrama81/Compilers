using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal sealed class ArraySyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public ArraySyntax([Terminal("[")] Token open, ArrayListSyntax list, [Terminal("]")] Token close)
    {
        Start = open.Start;
        End = close.End;
        // An empty final slot represents the trailing comma when one is present.
        TrailingComma = list.Previous is not null && list.Last.Argument is null;
        Elements = ArrayListSyntax.ToArray(list.Last.Argument is null ? list.Previous : list);
    }

    public IReadOnlyList<ArrayElementSyntax> Elements { get; }
    public bool TrailingComma { get; }
    public int Start { get; }
    public int End { get; }
}

internal sealed class ArrayListSyntax
{
    [Nonterminal]
    public ArrayListSyntax(ArrayElementSyntax element) => Last = element;

    [Nonterminal]
    public ArrayListSyntax(ArrayListSyntax previous, [Terminal(",")] Token comma, ArrayElementSyntax element)
    {
        Previous = previous;
        Last = element;
    }

    public ArrayListSyntax? Previous { get; }
    public ArrayElementSyntax Last { get; }

    public static ArrayElementSyntax[] ToArray(ArrayListSyntax? list)
    {
        List<ArrayElementSyntax> elements = new();
        for (; list is not null; list = list.Previous) elements.Add(list.Last);
        elements.Reverse();
        return elements.ToArray();
    }
}

internal sealed class ArrayElementSyntax
{
    [Nonterminal]
    public ArrayElementSyntax() { }

    [Nonterminal]
    public ArrayElementSyntax(ArgumentSyntax argument) => Argument = argument;

    public ArgumentSyntax? Argument { get; }
}

internal sealed class ObjectSyntax : IMemberExpressionSyntax
{
    [Nonterminal]
    public ObjectSyntax([Terminal("{")] Token open, [Terminal("}")] Token close)
        : this(open, close, null, trailingComma: false) { }

    [Nonterminal]
    public ObjectSyntax([Terminal("{")] Token open, ObjectPropertyListSyntax properties, [Terminal("}")] Token close)
        : this(open, close, properties, trailingComma: false) { }

    [Nonterminal]
    public ObjectSyntax([Terminal("{")] Token open, ObjectPropertyListSyntax properties, [Terminal(",")] Token comma,
        [Terminal("}")] Token close) : this(open, close, properties, trailingComma: true) { }

    private ObjectSyntax(Token open, Token close, ObjectPropertyListSyntax? properties, bool trailingComma)
    {
        Start = open.Start;
        End = close.End;
        TrailingComma = trailingComma;
        Properties = ObjectPropertyListSyntax.ToArray(properties);
    }

    public IReadOnlyList<ObjectPropertySyntax> Properties { get; }
    public bool TrailingComma { get; }
    public int Start { get; }
    public int End { get; }
}

internal sealed class ObjectPropertyListSyntax
{
    [Nonterminal]
    public ObjectPropertyListSyntax(ObjectPropertySyntax property) => Last = property;

    [Nonterminal]
    public ObjectPropertyListSyntax(ObjectPropertyListSyntax previous, [Terminal(",")] Token comma,
        ObjectPropertySyntax property)
    {
        Previous = previous;
        Last = property;
    }

    public ObjectPropertyListSyntax? Previous { get; }
    public ObjectPropertySyntax Last { get; }

    public static ObjectPropertySyntax[] ToArray(ObjectPropertyListSyntax? list)
    {
        List<ObjectPropertySyntax> properties = new();
        for (; list is not null; list = list.Previous) properties.Add(list.Last);
        properties.Reverse();
        return properties.ToArray();
    }
}

internal sealed class ObjectPropertySyntax
{
    [Nonterminal]
    public ObjectPropertySyntax(ObjectMethodSyntax method)
    {
        Name = method.Name;
        Method = method;
    }

    [Nonterminal]
    public ObjectPropertySyntax(PropertyNameSyntax name, [Terminal(":")] Token colon, IAssignmentSyntax value)
    {
        Name = name;
        Value = value;
        IsDataProperty = true;
    }

    [Nonterminal]
    public ObjectPropertySyntax(IdentifierSyntax shorthand)
    {
        Name = new PropertyNameSyntax(shorthand.Token);
        Value = shorthand;
    }

    [Nonterminal]
    public ObjectPropertySyntax(IdentifierSyntax name, [Terminal("=")] Token equals, IAssignmentSyntax initializer)
    {
        Name = new PropertyNameSyntax(name.Token);
        InitializedName = name;
        Value = initializer;
    }

    [Nonterminal]
    public ObjectPropertySyntax([Terminal("...")] Token spread, IAssignmentSyntax value)
    {
        Spread = spread;
        Value = value;
    }

    public PropertyNameSyntax? Name { get; }
    public Token? Spread { get; }
    public IdentifierSyntax? InitializedName { get; }
    public bool IsDataProperty { get; }
    public IAssignmentSyntax? Value { get; }
    public ObjectMethodSyntax? Method { get; }
}

internal sealed class PropertyNameSyntax
{
    [Nonterminal]
    public PropertyNameSyntax([Terminal("property-name")] Token name)
    {
        Name = name;
        Start = name.Start;
        End = name.End;
    }

    [Nonterminal]
    public PropertyNameSyntax([Terminal("[")] Token open, IAssignmentSyntax expression, [Terminal("]")] Token close)
    {
        Expression = expression;
        Start = open.Start;
        End = close.End;
    }

    public Token? Name { get; }
    public IAssignmentSyntax? Expression { get; }
    public int Start { get; }
    public int End { get; }
}

internal sealed class ObjectMethodSyntax
{
    [Nonterminal]
    public ObjectMethodSyntax(ResumableMethodSyntax<PropertyNameSyntax> method)
    {
        Name = method.Name;
        Parameters = method.Parameters;
        Body = method.Body;
        Flavor = method.Flavor;
        Start = method.Start;
    }

    [Nonterminal]
    public ObjectMethodSyntax(PropertyNameSyntax name, [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.NewTarget | GrammarFlags.SuperProperty),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.NewTarget | GrammarFlags.SuperProperty),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body)
        : this(name, null, open, parameters, body) { }

    [Nonterminal]
    public ObjectMethodSyntax([Terminal("method-accessor")] Token accessor, PropertyNameSyntax name,
        [Terminal("(")] Token open,
        [GrammarContext(Enable = (int)(GrammarFlags.NewTarget | GrammarFlags.SuperProperty),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FormalParametersSyntax parameters, [Terminal(")")] Token close,
        [GrammarContext(Enable = (int)(GrammarFlags.NewTarget | GrammarFlags.SuperProperty),
            Disable = (int)(GrammarFlags.FunctionOperators | GrammarFlags.FunctionReferences))]
        FunctionBodySyntax body) : this(name, accessor, open, parameters, body) { }

    private ObjectMethodSyntax(PropertyNameSyntax name, Token? accessor, Token open,
        FormalParametersSyntax parameters, FunctionBodySyntax body)
    {
        Name = name;
        Accessor = accessor;
        Parameters = parameters;
        Body = body;
        Start = accessor?.Start ?? name.Start;
        SyntaxDirectives.ValidateAccessorParameters(accessor, open, parameters, body);
        SyntaxDirectives.ValidateFunction(open, null, parameters, body.Statements, unique: true);
    }

    public PropertyNameSyntax Name { get; }
    public Token? Accessor { get; }
    public FunctionFlavor Flavor { get; }
    public FormalParametersSyntax Parameters { get; }
    public FunctionBodySyntax Body { get; }
    public int Start { get; }
    public int End => Body.End;
}

using Mellow.Compilers;

namespace Mellow.Script.Syntax;

internal sealed class FormalParametersSyntax
{
    [Nonterminal]
    public FormalParametersSyntax() => Items = [];

    [Nonterminal]
    public FormalParametersSyntax(ParameterListSyntax items) : this(items, trailingComma: false) { }

    [Nonterminal]
    public FormalParametersSyntax(ParameterListSyntax items, [Terminal(",")] Token comma)
        : this(items, trailingComma: true) { }

    private FormalParametersSyntax(ParameterListSyntax items, bool trailingComma)
    {
        TrailingComma = trailingComma;
        List<ParameterSyntax> parameters = new();
        for (ParameterListSyntax? item = items; item is not null; item = item.Previous) parameters.Add(item.Last);
        parameters.Reverse();
        for (int index = 0; index < parameters.Count; index++)
        {
            if (parameters[index].Rest is Token rest && (index != parameters.Count - 1 || trailingComma))
                throw new EarlySyntaxError("Rest parameter must end the parameter list", rest.Start, rest.End);
        }
        Items = parameters.ToArray();
    }

    public IReadOnlyList<ParameterSyntax> Items { get; }
    public bool TrailingComma { get; }
    public bool IsSimple => Items.All(parameter => parameter is
        { Binding.Pattern: IdentifierSyntax, DefaultValue: null, Rest: null });
}

internal sealed class ParameterListSyntax
{
    [Nonterminal]
    public ParameterListSyntax(ParameterSyntax parameter) => Last = parameter;

    [Nonterminal]
    public ParameterListSyntax(ParameterListSyntax previous, [Terminal(",")] Token comma, ParameterSyntax parameter)
    {
        Previous = previous;
        Last = parameter;
    }

    public ParameterListSyntax? Previous { get; }
    public ParameterSyntax Last { get; }
}

internal sealed class ParameterSyntax
{
    [Nonterminal]
    public ParameterSyntax(BindingSyntax binding) => Binding = binding;

    [Nonterminal]
    public ParameterSyntax(BindingSyntax binding, [Terminal("=")] Token equals, IAssignmentSyntax defaultValue)
    {
        Binding = binding;
        DefaultValue = defaultValue;
    }

    [Nonterminal]
    public ParameterSyntax([Terminal("...")] Token rest, BindingSyntax binding)
    {
        Rest = rest;
        Binding = binding;
    }

    public BindingSyntax Binding { get; }
    public IAssignmentSyntax? DefaultValue { get; }
    public Token? Rest { get; }
}

internal sealed class BindingSyntax
{
    [Nonterminal]
    public BindingSyntax([Terminal("binding-identifier")] Token identifier) : this(new IdentifierSyntax(identifier))
    {
        if ((identifier.Flags & TokenFlags.ReservedBinding) != 0)
            throw new EarlySyntaxError("Reserved binding identifier", identifier.Start, identifier.End);
    }

    public BindingSyntax(IdentifierSyntax identifier) : this((IExpressionSyntax)identifier) { }

    [Nonterminal]
    public BindingSyntax(ArraySyntax array) : this((IExpressionSyntax)array) { }

    [Nonterminal]
    public BindingSyntax(ObjectSyntax obj) : this((IExpressionSyntax)obj) { }

    private BindingSyntax(IExpressionSyntax pattern)
    {
        Pattern = pattern;
        List<Token> identifiers = new();
        Collect(pattern, identifiers);
        Identifiers = identifiers.ToArray();
    }

    public IExpressionSyntax Pattern { get; }
    public IReadOnlyList<Token> Identifiers { get; }

    private static void Collect(IExpressionSyntax syntax, List<Token> names)
    {
        switch (syntax)
        {
            case IdentifierSyntax identifier:
                names.Add(identifier.Token);
                break;
            case ArraySyntax array:
                for (int index = 0; index < array.Elements.Count; index++)
                {
                    if (array.Elements[index].Argument is not ArgumentSyntax argument) continue;
                    if (argument.Spread is Token rest)
                    {
                        RequireLast(rest, index, array.Elements.Count, array.TrailingComma);
                        Collect(argument.Value, names);
                    }
                    else CollectElement(argument.Value, names);
                }
                break;
            case ObjectSyntax obj:
                for (int index = 0; index < obj.Properties.Count; index++)
                {
                    ObjectPropertySyntax property = obj.Properties[index];
                    if (property.Method is ObjectMethodSyntax method)
                        throw new EarlySyntaxError("A binding pattern cannot contain a method", method.Start, method.End);
                    if (property.Spread is Token rest)
                    {
                        RequireLast(rest, index, obj.Properties.Count, obj.TrailingComma);
                        if (property.Value is not IdentifierSyntax)
                            throw new EarlySyntaxError("Expected a binding identifier after object rest",
                                property.Value!.Start, property.Value.End);
                        Collect(property.Value, names);
                    }
                    else if (property.InitializedName is IdentifierSyntax initialized)
                        Collect(initialized, names);
                    else CollectElement(property.Value!, names);
                }
                break;
            default:
                throw new EarlySyntaxError("Invalid binding pattern", syntax.Start, syntax.End);
        }
    }

    private static void CollectElement(IExpressionSyntax expression, List<Token> names) =>
        Collect(expression is AssignmentSyntax { Operator.Value: "=" } initializer ? initializer.Left : expression, names);

    private static void RequireLast(Token rest, int index, int count, bool trailingComma)
    {
        if (index != count - 1 || trailingComma)
            throw new EarlySyntaxError("Rest element must end the binding pattern", rest.Start, rest.End);
    }
}

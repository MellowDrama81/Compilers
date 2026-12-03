namespace Mellow.EcmaScript.Syntax;

internal static class SyntaxDirectives
{
    public static void ValidateAccessorParameters(Token? accessor, Token open, FormalParametersSyntax parameters,
        FunctionBodySyntax body)
    {
        if (accessor is Token kind &&
            (kind.Value == "get" && parameters.Items.Count != 0 ||
             kind.Value == "set" && (parameters.Items.Count != 1 || parameters.Items[0].Rest is not null || parameters.TrailingComma)))
            throw new EarlySyntaxError("Invalid accessor parameters", open.Start, body.Start);
    }
    public static void ValidateFunction(Token start, Token? name, FormalParametersSyntax parameters,
        StatementListSyntax<IStatementSyntax> body, bool unique = false)
    {
        Token? directive = UseStrict(body);
        bool strict = directive is not null || (start.Flags & TokenFlags.StrictContext) != 0;
        if (strict && name is Token binding) RequireStrictBinding(binding);
        ValidateParameters(parameters, directive, strict, unique);
        DeclarationValidation.Validate(body.ToArray(), functionsAreLexical: false, allowDuplicateFunctions: false,
            parameters.Items.SelectMany(parameter => parameter.Binding.Identifiers));
    }

    public static Token? UseStrict<TStatement>(StatementListSyntax<TStatement> body) where TStatement : class
    {
        foreach (TStatement statement in body.ToArray())
        {
            if (statement is not ExpressionStatementSyntax { Expression: LiteralSyntax { Token.Kind: TokenKind.String } literal })
                break;
            if (literal.Token is { ContainsEscape: false, Value: "use strict" }) return literal.Token;
        }
        return null;
    }

    public static void ValidateParameters(FormalParametersSyntax parameters, Token? strictDirective, bool strict, bool unique = false)
    {
        if (!parameters.IsSimple && strictDirective is Token directive)
            throw new EarlySyntaxError("A function with non-simple parameters cannot declare 'use strict'", directive.Start, directive.End);

        if (!strict && !unique && parameters.IsSimple) return;
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (ParameterSyntax parameter in parameters.Items)
        {
            foreach (Token identifier in parameter.Binding.Identifiers)
            {
                if (strict) RequireStrictBinding(identifier);
                if (!seen.Add(identifier.Value!))
                    throw new EarlySyntaxError("Duplicate parameter name", identifier.Start, identifier.End);
            }
        }
    }

    public static void RequireStrictBinding(Token name)
    {
        if (name.Value is "eval" or "arguments" || EcmaTerminals.IsStrictReserved(name.Value))
            throw new EarlySyntaxError("Invalid binding name in strict mode", name.Start, name.End);
    }
}

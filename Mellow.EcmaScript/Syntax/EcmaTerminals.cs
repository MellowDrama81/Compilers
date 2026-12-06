using Mellow.Compilers;

namespace Mellow.EcmaScript.Syntax;

internal sealed class EcmaTerminals(SourceText source, bool annexB)
{
    // TokenKind.ToString boxes and formats on every call, and the parser tries kind terminals at every token.
    private static readonly string[] KindNames = Enum.GetValues<TokenKind>().Select(kind => kind.ToString())
        .ToArray();

    public bool Match(LexicalTokenSource<Token, EcmaSyntaxException> tokens, Token token,
        int offset, int grammarContext, TerminalAttribute terminal, out TerminalMatch match)
    {
        match = default;
        GrammarFlags context = (GrammarFlags)grammarContext;
        bool strict = (context & GrammarFlags.Strict) != 0;
        if (strict)
        {
            if ((token.Flags & TokenFlags.LegacySyntax) != 0)
            {
                tokens.ReportError(offset, new EcmaSyntaxException("Legacy literal syntax is forbidden in strict mode",
                    source.Span(token.Start, token.End)));
                return false;
            }
            token = token with { Flags = token.Flags | TokenFlags.StrictContext };
        }
        else if (annexB)
        {
            token = token with { Flags = token.Flags | TokenFlags.AnnexB };
        }

        if (terminal.Name is "semicolon" or "do-while-semicolon")
        {
            if (token is { Kind: TokenKind.Punctuator, Value: ";" })
            {
                match = new TerminalMatch(token, token.End);
                return true;
            }
            if (terminal.Name == "semicolon" && !token.LineBreakBefore && token.Kind != TokenKind.EndOfFile &&
                token is not { Kind: TokenKind.Punctuator, Value: "}" }) return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset, Value: ";"), offset, Cost: 1,
                OnlyAtOffendingToken: true);
            return true;
        }
        if (terminal.Name == "no-line-break")
        {
            if (token.LineBreakBefore) return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name == "no-else")
        {
            if (token is { Kind: TokenKind.Identifier, Value: "else", ContainsEscape: false }) return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name == "for-expression-start")
        {
            if (token is { Kind: TokenKind.Identifier, Value: "let", ContainsEscape: false } &&
                tokens.Read(token.End) is { Kind: TokenKind.Punctuator, Value: "[" }) return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name is "for-of-expression-start" or "for-await-expression-start")
        {
            if (token is { Kind: TokenKind.Identifier, ContainsEscape: false } &&
                (token.Value == "let" || terminal.Name == "for-of-expression-start" && token.Value == "async" &&
                    tokens.Read(token.End) is { Kind: TokenKind.Identifier, Value: "of", ContainsEscape: false }))
                return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name == "arrow-expression-start")
        {
            if (token is { Kind: TokenKind.Punctuator, Value: "{" }) return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name == "export-default-expression-start")
        {
            if (token is { Kind: TokenKind.Identifier, ContainsEscape: false } &&
                (token.Value is "function" or "class" ||
                 token.Value == "async" && tokens.Read(token.End) is
                    { Kind: TokenKind.Identifier, Value: "function", LineBreakBefore: false, ContainsEscape: false }))
                return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name == "expression-statement-start")
        {
            if (token.Kind == TokenKind.Punctuator && token.Value == "{") return false;
            if (token.Kind == TokenKind.Identifier && !token.ContainsEscape)
            {
                if (token.Value is "function" or "class") return false;
                if (token.Value is "let" or "async" && tokens.Read(token.End) is Token next &&
                    (token.Value == "let" && next is { Kind: TokenKind.Punctuator, Value: "[" } ||
                     token.Value == "async" && next is { Kind: TokenKind.Identifier, Value: "function",
                         LineBreakBefore: false, ContainsEscape: false }))
                    return false;
            }
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name == "variable-statement-start")
        {
            if ((context & GrammarFlags.EmbeddedStatement) != 0 && token.Value != "var") return false;
            match = new TerminalMatch(new Token(TokenKind.Punctuator, offset, offset), offset);
            return true;
        }
        if (terminal.Name is "identifier" or "binding-identifier")
        {
            if (token.Kind != TokenKind.Identifier || IsReserved(token.Value)) return false;
            bool reserved = strict && IsStrictReserved(token.Value) ||
                token.Value == "yield" && (context & GrammarFlags.YieldReserved) != 0 ||
                token.Value == "await" && (context & (GrammarFlags.AwaitReserved | GrammarFlags.Module)) != 0;
            if (reserved)
            {
                if (terminal.Name != "binding-identifier" || token.Value is not ("yield" or "await")) return false;
                token = token with { Flags = token.Flags | TokenFlags.ReservedBinding };
            }
        }
        else if (terminal.Name is "yield-keyword" or "await-keyword")
        {
            bool isYield = terminal.Name == "yield-keyword";
            if (token.Kind != TokenKind.Identifier || token.ContainsEscape ||
                token.Value != (isYield ? "yield" : "await") ||
                (context & (isYield ? GrammarFlags.YieldExpression : GrammarFlags.AwaitExpression)) == 0)
                return false;
        }
        else if (terminal.Name is "new-target" or "super-property" or "super-call")
        {
            GrammarFlags required = terminal.Name switch
            {
                "new-target" => GrammarFlags.NewTarget,
                "super-property" => GrammarFlags.SuperProperty,
                _ => GrammarFlags.SuperCall,
            };
            if (token.Kind != TokenKind.Identifier || token.ContainsEscape ||
                token.Value != (required == GrammarFlags.NewTarget ? "new" : "super") ||
                (context & required) == 0)
                return false;
        }
        else if (terminal.Name == "import-meta")
        {
            if (token.Kind != TokenKind.Identifier || token.ContainsEscape || token.Value != "import" ||
                (context & GrammarFlags.Module) == 0) return false;
        }
        else if (terminal.Name == "member-name")
        {
            if (token.Kind is not (TokenKind.Identifier or TokenKind.PrivateIdentifier)) return false;
        }
        else if (terminal.Name == "module-name")
        {
            if (token.Kind is not (TokenKind.Identifier or TokenKind.String)) return false;
        }
        else if (terminal.Name == "property-name")
        {
            if (token.Kind is not (TokenKind.Identifier or TokenKind.String or TokenKind.Number or TokenKind.BigInt))
                return false;
        }
        else if (terminal.Name == "declaration-kind")
        {
            if (token.Kind != TokenKind.Identifier || token.ContainsEscape || token.Value is not ("const" or "let" or "var"))
                return false;
        }
        else if (terminal.Name == "annex-b-var")
        {
            if (!annexB || strict || token is not { Kind: TokenKind.Identifier, Value: "var", ContainsEscape: false })
                return false;
        }
        else if (terminal.Name == "method-accessor")
        {
            if (token.Kind != TokenKind.Identifier || token.ContainsEscape || token.Value is not ("get" or "set"))
                return false;
        }
        else if (terminal.Name == "jump-keyword")
        {
            if (token.Kind != TokenKind.Identifier || token.ContainsEscape || token.Value is not ("break" or "continue"))
                return false;
        }
        else if (terminal.Name.StartsWith("op-", StringComparison.Ordinal))
        {
            if (!MatchesOperator(terminal.Name, token)) return false;
        }
        else if (char.IsAsciiLetterUpper(terminal.Name[0]))
        {
            if (!string.Equals(terminal.Name, KindNames[(int)token.Kind], StringComparison.Ordinal)) return false;
        }
        else if (token.Value != terminal.Name ||
            token.Kind is not (TokenKind.Punctuator or TokenKind.Identifier) || token.ContainsEscape)
        {
            return false;
        }
        match = new TerminalMatch(token, token.End);
        return true;
    }

    private static bool MatchesOperator(string name, Token token)
    {
        if (name == "op-primitive" && token.Kind is TokenKind.String or TokenKind.BigInt) return true;
        if (token.ContainsEscape || token.Kind is not (TokenKind.Identifier or TokenKind.Punctuator)) return false;
        string? text = token.Value;
        return name switch
        {
            "op-primitive" => text is "true" or "false" or "null" or "this",
            "op-equality" => text is "==" or "!=" or "===" or "!==",
            "op-relational" => text is "<" or ">" or "<=" or ">=" or "in" or "instanceof",
            "op-shift" => text is "<<" or ">>" or ">>>",
            "op-additive" => text is "+" or "-",
            "op-multiplicative" => text is "*" or "/" or "%",
            "op-unary" => text is "+" or "-" or "!" or "~" or "typeof" or "void" or "delete",
            "op-update" => text is "++" or "--",
            "op-assignment" => text is "=" or "+=" or "-=" or "*=" or "/=" or "%=" or "**=" or
                "<<=" or ">>=" or ">>>=" or "&=" or "^=" or "|=" or "&&=" or "||=" or "??=",
            _ => throw new InvalidOperationException($"Unknown operator category '{name}'"),
        };
    }

    internal static bool IsReserved(string? name) => name is
        "break" or "case" or "catch" or "class" or "const" or "continue" or "debugger" or "default" or
        "delete" or "do" or "else" or "enum" or "export" or "extends" or "false" or "finally" or "for" or
        "function" or "if" or "import" or "in" or "instanceof" or "new" or "null" or "return" or "super" or
        "switch" or "this" or "throw" or "true" or "try" or "typeof" or "var" or "void" or "while" or "with";

    internal static bool IsStrictReserved(string? name) => name is "implements" or "interface" or
        "let" or "package" or "private" or "protected" or "public" or "static" or "yield";
}

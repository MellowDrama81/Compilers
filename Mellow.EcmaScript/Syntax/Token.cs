namespace Mellow.EcmaScript.Syntax;

internal enum TokenKind
{
    EndOfFile,
    Identifier,
    PrivateIdentifier,
    Number,
    BigInt,
    String,
    RegularExpression,
    NoSubstitutionTemplate,
    TemplateHead,
    TemplateMiddle,
    TemplateTail,
    Punctuator,
}

[Flags]
internal enum LexicalGoal
{
    Division = 0,
    RegularExpression = 1,
    TemplateTail = 2,
}

[Flags]
internal enum TokenFlags
{
    None = 0,
    LineBreakBefore = 1,
    ContainsEscape = 2,
    LegacySyntax = 4,
    InvalidTemplateEscape = 8,
    LegacyOctalInteger = 16,
    StrictContext = 32,
    AnnexB = 64,
    ReservedBinding = 128,
}

[Flags]
internal enum GrammarFlags
{
    None = 0,
    Strict = 1,
    YieldReserved = 2,
    YieldExpression = 4,
    AwaitReserved = 8,
    AwaitExpression = 16,
    Module = 32,
    NewTarget = 64,
    SuperProperty = 128,
    SuperCall = 256,
    ForbidArguments = 512,
    EmbeddedStatement = 1024,
    FunctionOperators = YieldReserved | YieldExpression | AwaitReserved | AwaitExpression,
    FunctionReferences = NewTarget | SuperProperty | SuperCall,
}

internal readonly record struct Token(TokenKind Kind, int Start, int End, TokenFlags Flags = TokenFlags.None,
    string? Value = null)
{
    public bool LineBreakBefore => (Flags & TokenFlags.LineBreakBefore) != 0;
    public bool ContainsEscape => (Flags & TokenFlags.ContainsEscape) != 0;
}

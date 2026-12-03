namespace Mellow.EcmaScript.Syntax;

internal sealed partial class EcmaLexicalReader
{
    private static readonly string[] punctuators =
    [
        ">>>=", "===", "!==", ">>>", "<<=", ">>=", "**=", "&&=", "||=", "??=", "...",
        "=>", "==", "!=", "<=", ">=", "++", "--", "<<", ">>", "&&", "||", "??", "**",
        "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=",
    ];

    internal Token ReadPunctuator()
    {
        int start = Offset;
        if (Matches("?.") && !IsDigit(At(Offset + 2))) return Finish("?.");
        if (ReadLiteral(punctuators) is string punctuator)
            return new Token(TokenKind.Punctuator, start, Offset, Value: punctuator);
        char single = Text[Offset];
        if ("{}()[];:,.?~!+-*/%<>=&|^".Contains(single)) return Finish(single.ToString());
        throw Error("Unexpected character", Offset);

        Token Finish(string value)
        {
            Offset += value.Length;
            return new Token(TokenKind.Punctuator, start, Offset, Value: value);
        }
    }
}

namespace Mellow.Compilers
{
    public class Token
    {
        public Token(TokenIdentifier identifier, int start, string value)
        {
            Identifier = identifier;
            Position = start;
            Value = value;
        }

        public TokenIdentifier Identifier { get; }
        public int Position { get; }
        public string Value { get; }
    }
}

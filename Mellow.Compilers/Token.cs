namespace Mellow.Compilers
{
    public class Token
    {
        public Token(string type, int start, string value)
        {
            Type = type;
            Position = start;
            Value = value;
        }

        public string Type { get; }
        public int Position { get; }
        public string Value { get; }
    }
}

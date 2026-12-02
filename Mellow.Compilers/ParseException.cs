namespace Mellow.Compilers
{
    /// <summary>
    /// The input doesn't match the grammar. <see cref="Index"/>, <see cref="Line"/> and <see cref="Column"/> say where:
    /// the first character that no way of parsing the input could take, or, if the input stopped too soon, just after
    /// its last character that wasn't whitespace.
    /// </summary>
    /// <remarks>
    /// The message starts with <c>Not complete</c>, as it always has, then says what was found and where:
    /// <c>Not complete: unexpected ')' at line 2, column 7</c>, or <c>Not complete: unexpected end of input at line 3, column 1</c>.
    /// </remarks>
    public class ParseException : Exception
    {
        private ParseException(string message, int index, int line, int column, char? character) : base(message)
        {
            Index = index;
            Line = line;
            Column = column;
            Character = character;
        }

        /// <summary>The index in the input where the problem is.</summary>
        public int Index { get; }

        /// <summary>The line of the problem, counting from 1 (lines end at <c>\n</c>).</summary>
        public int Line { get; }

        /// <summary>The column of the problem, counting from 1.</summary>
        public int Column { get; }

        /// <summary>The character that couldn't be parsed, or <c>null</c> if the input ended too soon.</summary>
        public char? Character { get; }

        /// <summary>Whether the input ended before it was complete, rather than containing something wrong.</summary>
        public bool IsEndOfInput => Character is null;

        /// <summary>An error for <paramref name="character"/>, which no way of parsing the input could take.</summary>
        public static ParseException Unexpected(char character, int index, int line, int column) =>
            new ParseException($"Not complete: unexpected {Describe(character)} at line {line}, column {column}", index, line, column, character);

        /// <summary>An error for input that ended before it was complete.</summary>
        public static ParseException EndOfInput(int index, int line, int column) =>
            new ParseException($"Not complete: unexpected end of input at line {line}, column {column}", index, line, column, null);

        private static string Describe(char character) => character switch
        {
            '\n' => "line break",
            '\r' => "carriage return",
            '\t' => "tab",
            ' ' => "space",
            '\'' => "\"'\"",
            _ when char.IsControl(character) => $"character U+{(int)character:X4}",
            _ => $"'{character}'",
        };
    }
}

using Mellow.Compilers.Patterns;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    /// <summary>A piece of the input that matched a literal, keyword or pattern, with where it starts.</summary>
    public class Token
    {
        public Token(int index, string value) : this(index, value, 0, 0) { }

        public Token(int index, string value, int line, int column)
        {
            Index = index;
            Value = value;
            Line = line;
            Column = column;
        }

        /// <summary>The index of its first character in the input.</summary>
        public int Index { get; }
        public string Value { get; }

        /// <summary>The line it starts on, counting from 1 (a line ends at <c>\n</c>), or 0 if it wasn't given.</summary>
        public int Line { get; }

        /// <summary>The column it starts at, counting from 1, or 0 if it wasn't given.</summary>
        public int Column { get; }
    }

    public class Token<T> : Token where T : IPattern
    {
        public Token(int index, string value) : base(index, value) { }

        public Token(int index, string value, int line, int column) : base(index, value, line, column) { }
    }
}

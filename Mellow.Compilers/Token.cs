using Mellow.Compilers.Patterns;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class Token
    {
        public Token(int index, string value)
        {
            Index = index;
            Value = value;
        }

        public int Index { get; }
        public string Value { get; }
    }

    public class Token<T> : Token where T : IPattern
    {
        public Token(int index, string value) : base(index, value) { }
    }
}

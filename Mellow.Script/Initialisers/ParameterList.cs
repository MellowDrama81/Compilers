using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Initialisers
{
    public class ParameterList<T>
    {
        [Nonterminal]
        public ParameterList(T value, [Literal(",")]Token separator, ParameterList<T> next)
        {
            Value = value;
            Separator = separator;
            Next = next;
        }


        [Nonterminal]
        public ParameterList(T value)
        {
            Value = value;
            Separator = null;
            Next = null;
        }

        public T Value { get; }
        public Token? Separator { get; }
        public ParameterList<T>? Next { get; }
    }
}

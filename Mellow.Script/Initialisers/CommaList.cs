//using Mellow.Compilers;
//using System;
//using System.Collections.Generic;
//using System.Linq;
//using System.Text;
//using System.Threading.Tasks;

//namespace Mellow.Script.Initialisers
//{
//    public class CommaList<T> : ISourceNode
//    {
//        [Nonterminal]
//        public CommaList(T value, [Literal(",")]Token separator, CommaList<T> next)
//        {
//            Value = value;
//            Separator = separator;
//            Next = next;
//        }


//        [Nonterminal]
//        public CommaList(T value)
//        {
//            Value = value;
//            Separator = null;
//            Next = null;
//        }

//        public T Value { get; }
//        public Token? Separator { get; }
//        public CommaList<T>? Next { get; }
//    }
//}

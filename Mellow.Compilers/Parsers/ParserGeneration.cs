using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class ParserGeneration
    {
        private readonly Dictionary<Type, TypeParser> typeParsers = new Dictionary<Type, TypeParser>();
        private readonly Dictionary<IMatcher, TokenParser> tokenParsers = new Dictionary<IMatcher, TokenParser>();

        public ParserGeneration(int index, char character)
        {
            Index = index;
            Character = character;
        }

        public int Index { get; }
        public char Character { get; }

        public TypeParser GetParser(Type type, TypeSet? ignore)
        {
            if (!typeParsers.TryGetValue(type, out TypeParser? parser))
            {
                parser = new TypeParser(type, ignore);
                typeParsers.Add(type, parser);
            }
            return parser;
        }

        public TokenParser GetParser(IMatcher matcher)
        {
            if (!tokenParsers.TryGetValue(matcher, out TokenParser? parser))
            {
                parser = new TokenParser(Index, matcher);
                tokenParsers.Add(matcher, parser);
            }
            return parser;
        }

    }
}

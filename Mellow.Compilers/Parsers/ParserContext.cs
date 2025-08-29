using Mellow.Compilers.Matchers;
using Mellow.Compilers.Patterns;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class ParserContext
    {
        private readonly Dictionary<Type, BaseParser> typeParsers = new Dictionary<Type, BaseParser>();
        private readonly Dictionary<Type, ClassParser> classParsers = new Dictionary<Type, ClassParser>();
        private readonly Dictionary<IMatcher, TokenParser> tokenParsers = new Dictionary<IMatcher, TokenParser>();

        public ParserContext(MatcherSource matcherSource, int index, char character)
        {
            MatcherSource = matcherSource;
            Index = index;
            Character = character;
        }

        public MatcherSource MatcherSource { get; }
        public int Index { get; }
        public char Character { get; }


        //public BaseParser GetParser(ParameterInfo parameter)
        //{
        //    if (parameter.ParameterType == typeof(Token))
        //    {
        //        LiteralAttribute ? literalAttribute = parameter.GetCustomAttribute<LiteralAttribute>();

        //        if (literalAttribute is not null)
        //            return GetParser(MatcherSource.Get(literalAttribute.Value));

        //        PatternAttribute? patternAttribute = parameter.GetCustomAttribute<PatternAttribute>();

        //        if (patternAttribute is not null)
        //            return GetParser(MatcherSource.Get(patternAttribute.PatternType));

        //        throw new Exception("Invalid Token parameter");
        //    }

        //    return GetTypeParser(parameter.ParameterType);
        //}

        public ClassParser GetClassParser(Type type)
        {
            if (!classParsers.TryGetValue(type, out ClassParser? parser))
            {
                parser = new ClassParser(type);
                classParsers.Add(type, parser);
            }
            return parser;
        }

        public BaseParser GetTypeParser(Type type)
        {
            if (!typeParsers.TryGetValue(type, out BaseParser? parser))
            {
                Type[] implementations = ParserHelpers.GetNonterminalImplementations(type).ToArray();

                //if (classCount == 0) 
                    //throw new Exception($"No definition for type {type}");

                if (implementations.Length == 1)
                {
                    parser = GetClassParser(implementations[0]);
                }
                else
                {
                    parser = new TypeParser(type);
                }
                
                typeParsers.Add(type, parser);
            }
            return parser;
        }

        public TokenParser GetLiteralParser(string literal) => GetParser(TokenBuilder.Default, MatcherSource.Get(literal));

        public TokenParser GetPatternParser(Type patternType) => GetParser(TokenBuilder.Get(patternType), MatcherSource.Get(patternType));

        private TokenParser GetParser(ITokenBuilder tokenBuilder, IMatcher matcher)
        {
            if (!tokenParsers.TryGetValue(matcher, out TokenParser? parser))
            {
                parser = new TokenParser(tokenBuilder, Index, matcher);
                tokenParsers.Add(matcher, parser);
            }
            return parser;
        }

        public TokenParser GetIgnoreParser(TypeSet typeSet) => GetParser(TokenBuilder.Default, MatcherSource.GetIgnore(typeSet));
    }
}

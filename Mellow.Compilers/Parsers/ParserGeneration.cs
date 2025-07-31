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
        private readonly MatcherSource matcherSource;
        private readonly int index;

        public ParserGeneration(MatcherSource matcherSource, int index)
        {
            this.matcherSource = matcherSource;
            this.index = index;
        }

        public BaseParser GetParser(ParameterInfo parameter)
        {
            if (parameter.ParameterType == typeof(Token))
            {
                LiteralAttribute? literalAttribute = parameter.GetCustomAttribute<LiteralAttribute>();

                if (literalAttribute is not null)
                    return GetLiteralParser(literalAttribute.Value);

                PatternAttribute? patternAttribute = parameter.GetCustomAttribute<PatternAttribute>();

                if (patternAttribute is not null)
                    return GetPatternParser(patternAttribute.PatternType);

                throw new Exception("Invalid Token parameter");
            }

            return GetParser(parameter.ParameterType);
        }

        public TypeParser GetParser(Type type)
        {
            if (!typeParsers.TryGetValue(type, out TypeParser? parser))
            {
                parser = new TypeParser(type);
                typeParsers.Add(type, parser);
            }            
            return parser;
        }

        public TokenParser GetLiteralParser(string literal) => GetParser(matcherSource.Get(literal));

        public TokenParser GetPatternParser(Type patternType) => GetParser(matcherSource.Get(patternType));

        public TokenParser GetParser(IMatcher matcher)
        {
            if (!tokenParsers.TryGetValue(matcher, out TokenParser? parser))
            {
                parser = new TokenParser(index, matcher);
                tokenParsers.Add(matcher, parser);
            }
            return parser;
        }
    }
}

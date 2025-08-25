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
        private readonly Dictionary<TypeSet, ParserContext> contexts;
                
        public ParserContext(MatcherSource matcherSource, ParserGeneration parserGeneration)
        {
            MatcherSource = matcherSource;
            ParserGeneration = parserGeneration;
            Ignore = TypeSet.Empty;
            contexts = new Dictionary<TypeSet, ParserContext>();
            contexts.Add(Ignore, this);
        }

        private ParserContext(ParserContext previous, TypeSet ignore)
        {
            MatcherSource = previous.MatcherSource;
            ParserGeneration = previous.ParserGeneration;
            Ignore = ignore;
            contexts = previous.contexts;
            contexts.Add(Ignore, this);
        }

        public MatcherSource MatcherSource { get; }
        public ParserGeneration ParserGeneration { get; }
        public TypeSet Ignore { get; }

        public int Index => ParserGeneration.Index;
        public char Character => ParserGeneration.Character;


        public BaseParser GetParser(ParameterInfo parameter)
        {
            if (parameter.ParameterType == typeof(Token))
            {
                LiteralAttribute ? literalAttribute = parameter.GetCustomAttribute<LiteralAttribute>();

                if (literalAttribute is not null)
                    return GetParser(MatcherSource.Get(literalAttribute.Value));

                PatternAttribute? patternAttribute = parameter.GetCustomAttribute<PatternAttribute>();

                if (patternAttribute is not null)
                    return GetParser(MatcherSource.Get(patternAttribute.PatternType));

                throw new Exception("Invalid Token parameter");
            }

            return GetParser(parameter.ParameterType);
        }


        private TokenParser GetParser(IMatcher matcher) => ParserGeneration.GetParser(matcher);

        public TypeParser GetParser(Type type) => ParserGeneration.GetParser(type, Ignore);
        public TokenParser GetIgnoreParser(TypeSet typeSet) => ParserGeneration.GetParser(MatcherSource.GetIgnore(typeSet));

        public ParserContext WithIgnore(TypeSet ignore)
        {
            if (contexts.TryGetValue(ignore, out ParserContext? context))
                return context;            
            return new ParserContext(this, ignore);
        }

        
    }
}

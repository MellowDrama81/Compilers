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
        private readonly Dictionary<IMatcher, IgnoreThenParser> ignoreThenParsers = new Dictionary<IMatcher, IgnoreThenParser>();
        
        private readonly IMatcher? ignoreMatcher;
        
        public ParserContext(MatcherSource matcherSource, ParserGeneration parserGeneration)
        {
            MatcherSource = matcherSource;
            ParserGeneration = parserGeneration;
            Ignore = TypeSet.Empty;
            ignoreMatcher = null;
            contexts = new Dictionary<TypeSet, ParserContext>();
            contexts.Add(Ignore, this);
        }

        private ParserContext(ParserContext previous, TypeSet ignore)
        {
            MatcherSource = previous.MatcherSource;
            ParserGeneration = previous.ParserGeneration;
            Ignore = ignore;
            ignoreMatcher = MatcherSource.Get(Ignore);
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

            return ParserGeneration.GetParser(parameter.ParameterType);
        }

        private BaseParser GetParser(IMatcher matcher)
        {
            if(ignoreMatcher is null) 
                return ParserGeneration.GetParser(matcher);

            if (!ignoreThenParsers.TryGetValue(matcher, out IgnoreThenParser? parser))
            {
                parser = new IgnoreThenParser(ignoreMatcher, matcher);
                ignoreThenParsers.Add(matcher, parser);
            }
            return parser;
        }



        public ParserContext WithIgnore(TypeSet ignore)
        {
            if (contexts.TryGetValue(ignore, out ParserContext? context))
                return context;            
            return new ParserContext(this, ignore);
        }

        
    }
}

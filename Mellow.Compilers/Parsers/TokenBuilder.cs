using Mellow.Compilers.Patterns;
using Mellow.Compilers.Utility;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class TokenBuilder : ITokenBuilder
    {
        private TokenBuilder() { }

        public Token Build(int index, string value) => new Token(index, value);

        private static readonly Dictionary<Type, ITokenBuilder> tokenBuilders = new Dictionary<Type, ITokenBuilder>();

        public static TokenBuilder Default { get; } = new TokenBuilder();

        public static ITokenBuilder Get(Type? patternType)
        {
            if (patternType is null) return Default;

            if (!tokenBuilders.TryGetValue(patternType, out ITokenBuilder? tokenBuilder))
            {
                Type tokenBuilderType = typeof(PatternTokenBuilder<>).MakeGenericType(patternType);
                tokenBuilder = (ITokenBuilder)Activator.CreateInstance(tokenBuilderType)!;
                tokenBuilders.Add(patternType, tokenBuilder);
            }

            return tokenBuilder;
        }

        private class PatternTokenBuilder<T> : ITokenBuilder where T : IPattern
        {
            public Token<T> Build(int index, string value) => new Token<T>(index, value);
            Token ITokenBuilder.Build(int index, string value) => Build(index, value);
        }
    }

    
}

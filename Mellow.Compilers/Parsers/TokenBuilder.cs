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

        public Token Build(int index, int line, int column, string value) => new Token(index, value, line, column);

        // Shared by every parse, which may run on different threads.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, ITokenBuilder> tokenBuilders = new();

        public static TokenBuilder Default { get; } = new TokenBuilder();

        public static ITokenBuilder Get(Type? patternType)
        {
            if (patternType is null) return Default;

            return tokenBuilders.GetOrAdd(patternType, patternType =>
                (ITokenBuilder)Activator.CreateInstance(typeof(PatternTokenBuilder<>).MakeGenericType(patternType))!);
        }

        private class PatternTokenBuilder<T> : ITokenBuilder where T : IPattern
        {
            public Token<T> Build(int index, int line, int column, string value) => new Token<T>(index, value, line, column);
            Token ITokenBuilder.Build(int index, int line, int column, string value) => Build(index, line, column, value);
        }
    }

    
}

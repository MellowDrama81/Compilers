using Mellow.Compilers.Utility;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public static class ParserHelpers
    {
        // Parsers are created for every type at every input position, so the reflection behind them is cached.
        // Loading an assembly can add new implementations, so that clears the implementation cache.
        private static readonly ConcurrentDictionary<Type, Type[]> implementations = new ConcurrentDictionary<Type, Type[]>();
        private static readonly ConcurrentDictionary<Type, ConstructorInfo[]> nonterminalConstructors = new ConcurrentDictionary<Type, ConstructorInfo[]>();

        static ParserHelpers()
        {
            AppDomain.CurrentDomain.AssemblyLoad += (sender, args) =>
            {
                implementations.Clear();
                // Which rules can start with what depends on the implementations, so that's worked out again too.
                FirstCharacters.Reset();
            };
        }

        public static bool IsNonterminal(Type type) => GetNonterminalConstructors(type).Length > 0;
        public static bool IsNonterminal(ConstructorInfo constructor) => constructor.GetCustomAttribute<NonterminalAttribute>() is not null;

        public static ConstructorInfo[] GetNonterminalConstructors(Type type) =>
            nonterminalConstructors.GetOrAdd(type, type => type.GetConstructors().Where(IsNonterminal).ToArray());

        public static IEnumerable<Type> GetNonterminalImplementations(Type type) =>
            implementations.GetOrAdd(type, type => type.GetImplementations().Where(IsNonterminal).ToArray());
    }
}

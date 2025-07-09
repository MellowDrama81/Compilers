using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class TypeMatcher : AnyMatcher
    {
        private Token? currentToken = null;

        public TypeMatcher(Type type)
            : base(GetMatchers(type))
        {
            Console.WriteLine($"TypeMatcher({type})");
        }

        private static IEnumerable<ConstructorMatcher> GetMatchers(Type type)
        {
            ConstructorInfo[] constructors = type.GetConstructors();

            foreach (ConstructorInfo constructor in constructors)
            {
                NonterminalAttribute? nonterminalAttribute = constructor.GetCustomAttribute<NonterminalAttribute>();
                if (nonterminalAttribute is not null)
                    yield return new ConstructorMatcher(constructor);
            }
        }

        public override void Write(MatcherGeneration generation, Token token)
        {
            if (token == currentToken) return;
            currentToken = token;
            base.Write(generation, token);
        }
    }
}

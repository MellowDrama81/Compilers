using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class MatcherGeneration
    {
        private readonly Dictionary<Type, TypeMatcher> generation = new Dictionary<Type, TypeMatcher>();

        public TypeMatcher GetMatcher(Type type)
        {
            if (generation.TryGetValue(type, out TypeMatcher? matcher))
                return matcher;

            matcher = new TypeMatcher(type);
            generation.Add(type, matcher);
            return matcher;
        }
    }
}

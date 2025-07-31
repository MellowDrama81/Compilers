using Mellow.Compilers.Patterns;
using Mellow.Compilers.Rules;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class MatcherSource
    {
        private readonly Dictionary<string, IMatcher> literalMatchers = new Dictionary<string, IMatcher>();
        private readonly Dictionary<Type, IMatcher> patternMatchers = new Dictionary<Type, IMatcher>();

        public IMatcher Get(string value)
        {
            if (!literalMatchers.TryGetValue(value, out IMatcher? matcher))
            {
                matcher = Pattern.Literal(value).Matcher;
                literalMatchers.Add(value, matcher);
            }

            return matcher;
        }

        public IMatcher Get(Type patternType)
        {
            if (!patternMatchers.TryGetValue(patternType, out IMatcher? matcher))
            {
                ConstructorInfo? constructor = patternType.GetConstructor(Type.EmptyTypes);
                if (constructor is null) throw new ArgumentException("Invalid pattern type");
                object instance = constructor.Invoke(Array.Empty<object>());
                Pattern? pattern = instance as Pattern;
                if (pattern is null) throw new ArgumentException("Invalid pattern type");
                matcher = pattern.Matcher;
                patternMatchers.Add(patternType, matcher);
            }

            return matcher;
        }
    }
}

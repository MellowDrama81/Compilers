using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public static class ParserHelpers
    {
        public static bool IsNonterminal(Type type) => type.GetConstructors().Any(IsNonterminal);
        public static bool IsNonterminal(ConstructorInfo constructor) => constructor.GetCustomAttribute<NonterminalAttribute>() is not null;

        public static IEnumerable<Type> GetImplementations(Type targetType) =>
            AppDomain.CurrentDomain.GetAssemblies().SelectMany(assembly => assembly.GetTypes()).Where(targetType.IsAssignableFrom);


        public static IEnumerable<Type> GetNonterminalImplementations(Type type) => GetImplementations(type).Where(IsNonterminal);
    }
}

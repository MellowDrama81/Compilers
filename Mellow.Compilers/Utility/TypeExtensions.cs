using Mellow.Compilers.Extensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Utility
{
    public static class TypeExtensions
    {
        public static IEnumerable<Type> ExpandInheritence(this Type type) => type.BaseType is null ? type.Yield() : type.BaseType.ExpandInheritence().Prepend(type);

        public static IEnumerable<Type> Expand(this Type type) => type.ExpandInheritence().Concat(type.GetInterfaces());

        public static IEnumerable<Type> GetAllTypes() => AppDomain.CurrentDomain.GetAssemblies().SelectMany(assembly => assembly.GetTypes());

        public static IEnumerable<Type> GetImplementations(this Type targetType)
            => targetType.IsGenericType ?
            GetAllTypes().SelectMany(type => ResolveGeneric(type, targetType)) :
            GetAllTypes().Where(targetType.IsAssignableFrom);

        private static IEnumerable<Type> ResolveGeneric(Type type, Type targetType)
        {
            if (type.IsGenericType)
            {
                foreach (Type expandedType in type.Expand())
                {
                    if (
                        GenericArgumentResolver.TryCreate(expandedType, targetType, out GenericArgumentResolver? resolver) &&
                        resolver.TryResolve(type, out Type? resolved))
                    {
                        yield return resolved;
                    }
                }
            }            
        }


    }
}

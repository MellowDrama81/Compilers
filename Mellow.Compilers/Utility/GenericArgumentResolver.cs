using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Utility
{
    public class GenericArgumentResolver
    {
        Dictionary<Type, Type> argumentMap;

        private GenericArgumentResolver(Dictionary<Type, Type> argumentMap)
        {
            this.argumentMap = argumentMap;
        }

        public bool TryResolve(Type type, [NotNullWhen(true)]out Type? resolved)
        {
            resolved = null;

            Type[] arguments = type.GetGenericArguments();

            for (int i = 0; i < arguments.Length; i++)
            {
                Type argument = arguments[i];
                if (argument.IsGenericParameter)
                {
                    if (!argumentMap.TryGetValue(argument, out Type? resolvedArgument))
                        return false;

                    arguments[i] = resolvedArgument;
                }
            }

            resolved = type.MakeGenericType(arguments);
            return true;
        }

        public static bool TryCreate(Type type, Type target, [NotNullWhen(true)] out GenericArgumentResolver? resolver)
        {
            resolver = null;

            if (!type.IsGenericType || type.GetGenericTypeDefinition() != target.GetGenericTypeDefinition()) return false;

            Type[] typeArguments = type.GetGenericArguments();
            Type[] targetArguments = target.GetGenericArguments();

            Dictionary<Type, Type> argumentMap = new Dictionary<Type, Type>();

            for (int i = 0; i < typeArguments.Length; i++)
            {
                Type typeArgument = typeArguments[i];

                if (typeArgument.IsGenericParameter)
                {
                    Type targetArgument = targetArguments[i];

                    if (argumentMap.TryGetValue(typeArgument, out Type? argument))
                    {
                        if (argument != targetArgument) return false;
                    }
                    else
                    {
                        argumentMap.Add(typeArgument, targetArgument);
                    }
                }
            }

            resolver = new GenericArgumentResolver(argumentMap);
            return true;
        }
    }
}

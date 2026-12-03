using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Utility
{
    public static class ReflectionExtensions
    {
        public static bool AcceptsNull(this PropertyInfo property)
        {
            NullabilityInfoContext context = new NullabilityInfoContext();
            NullabilityInfo info = context.Create(property);
            return info.WriteState == NullabilityState.Nullable || info.WriteState == NullabilityState.Unknown;
        }

        public static bool AcceptsNull(this ParameterInfo parameter)
        {
            NullabilityInfoContext context = new NullabilityInfoContext();
            NullabilityInfo info = context.Create(parameter);
            return info.WriteState == NullabilityState.Nullable || info.WriteState == NullabilityState.Unknown;
        }

        public static Type NotNullable(this Type type)
        {
            if(type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
                return type.GetGenericArguments()[0];
            return type;
        }
    }
}

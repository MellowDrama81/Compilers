using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.External
{
    public class MethodHelper : IEquatable<MethodHelper>
    {
        private ParameterHelper[] parameters;
        public MethodHelper(MethodInfo methodInfo)
        {
            MethodInfo = methodInfo;
            InstanceType = methodInfo.IsStatic ? null : methodInfo.DeclaringType;
            parameters = methodInfo.GetParameters().Select(parameterInfo => new ParameterHelper(parameterInfo)).ToArray();
        }

        public MethodInfo MethodInfo { get; }

        public Type? InstanceType { get; }

        public int CompareParameters(IValue instanceValue, IEnumerable<IValue> argumentValues)
        {
            object? instance = ValueWrapper.Unwrap(instanceValue);
            if(InstanceType is not null && (instance is null || !InstanceType.IsAssignableFrom(instance.GetType())))
                return -1;

            int count = 0;

            IEnumerator<IValue> argument = argumentValues.GetEnumerator();
            
            foreach (ParameterHelper parameter in parameters)
            {
                if (argument.MoveNext())
                {
                    if(!parameter.Accepts(argument.Current)) return -1;
                }
                else
                {
                    return parameter.ParameterInfo.IsOptional ? count : -1;
                }                
            }

            return count;
        }

        public bool Equals(MethodHelper? other) => other is not null && MethodInfo.Equals(other.MethodInfo);
        public override bool Equals(object? obj) => Equals(obj as MethodHelper);
        public override int GetHashCode() => MethodInfo.GetHashCode();
    }
}

using Mellow.EcmaScript.Utility;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
{
    public class MethodHelper : IEquatable<MethodHelper>
    {
        private readonly ParameterHelper[] parameters;
        public MethodHelper(MethodInfo methodInfo)
        {
            MethodInfo = methodInfo;
            InstanceType = methodInfo.IsStatic ? null : methodInfo.DeclaringType;
            parameters = methodInfo.GetParameters().Select(parameterInfo => new ParameterHelper(parameterInfo)).ToArray();
        }

        public MethodInfo MethodInfo { get; }

        public Type? InstanceType { get; }

        public IReadOnlyList<ParameterHelper> Parameters => parameters;

        /// <summary>
        /// Checks whether this method can be called with the given instance and arguments.
        /// Returns -1 if it cannot; otherwise a score where higher is a better match
        /// (methods that need fewer optional parameters filled with defaults score higher).
        /// </summary>
        public int CompareParameters(IValue instanceValue, IReadOnlyList<IValue> argumentValues)
        {
            // Open generic methods can't be invoked without type arguments.
            if (MethodInfo.ContainsGenericParameters) return -1;

            if (InstanceType is not null)
            {
                if (instanceValue is not ObjectWrapper wrapper || !InstanceType.IsInstanceOfType(wrapper.Instance))
                    return -1;
            }

            // Too many arguments.
            if (argumentValues.Count > parameters.Length) return -1;

            for (int i = 0; i < parameters.Length; i++)
            {
                if (i < argumentValues.Count)
                {
                    if (!parameters[i].Accepts(argumentValues[i])) return -1;
                }
                else if (!parameters[i].ParameterInfo.IsOptional)
                {
                    return -1;
                }
            }

            int defaulted = parameters.Length - argumentValues.Count;
            return int.MaxValue - defaulted;
        }

        /// <summary>
        /// Returns true if this method is at least as specific as <paramref name="other"/> for
        /// every supplied argument and strictly more specific for at least one.
        /// </summary>
        public bool IsBetterThan(MethodHelper other, IReadOnlyList<IValue> argumentValues)
        {
            bool better = false;

            int instanceCompare = CompareSpecificity(InstanceType, other.InstanceType);
            if (instanceCompare < 0) return false;
            if (instanceCompare > 0) better = true;

            for (int i = 0; i < argumentValues.Count; i++)
            {
                int compare = parameters[i].CompareSpecificity(other.parameters[i], argumentValues[i]);
                if (compare < 0) return false;
                if (compare > 0) better = true;
            }

            return better;
        }

        private static int CompareSpecificity(Type? x, Type? y)
        {
            if (x is null || y is null) return 0;
            // InheritenceComparer orders base types first, so a positive result means x is more derived.
            return new InheritenceComparer().Compare(x, y);
        }

        public IValue Invoke(IValue instanceValue, IReadOnlyList<IValue> argumentValues)
        {
            object? instance = InstanceType is null ? null : ((ObjectWrapper)instanceValue).Instance;

            object?[] converted = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                converted[i] = i < argumentValues.Count
                    ? parameters[i].Convert(argumentValues[i])
                    : parameters[i].DefaultValue;
            }

            object? result;
            try
            {
                result = MethodInfo.Invoke(instance, converted);
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }

            if (MethodInfo.ReturnType == typeof(void)) return UndefinedValue.Instance;

            return ValueWrapper.Wrap(result);
        }

        public bool Equals(MethodHelper? other) => other is not null && MethodInfo.Equals(other.MethodInfo);
        public override bool Equals(object? obj) => Equals(obj as MethodHelper);
        public override int GetHashCode() => MethodInfo.GetHashCode();
        public override string ToString() => MethodInfo.ToString() ?? MethodInfo.Name;
    }
}

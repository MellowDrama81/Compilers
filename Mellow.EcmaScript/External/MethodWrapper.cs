using Mellow.EcmaScript.Utility;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.External
{
    public class MethodWrapper : BaseFunction, IEquatable<MethodWrapper>
    {
        private readonly HashSet<MethodHelper> methods;
        public MethodWrapper(IEnumerable<MethodInfo> methods)
        {
            this.methods = new HashSet<MethodHelper>(methods.Select(method => new MethodHelper(method)));

            HashCode hashCode = new HashCode();
            foreach(int code in this.methods.Select(method=>method.GetHashCode()).Order())
                hashCode.Add(code);
            HashCode = hashCode.ToHashCode();
        }
                
        public override IValue Call(IValue thisValue, IEnumerable<IValue> arguments)
        {
            IValue[] argumentArray = arguments.ToArray();

            // Find the applicable methods with the best score (fewest defaulted optional parameters).
            IGrouping<int, MethodHelper>? paramGroup = methods
                .GroupBy(method => method.CompareParameters(thisValue, argumentArray))
                .Where(group => group.Key >= 0)
                .MaxBy(group => group.Key);

            if (paramGroup is null)
                throw new Exception($"No overload of '{Name}' accepts {argumentArray.Length} argument(s) of the given types");

            MethodHelper[] candidates = paramGroup.ToArray();

            // Keep only the candidates that no other candidate beats on specificity.
            MethodHelper[] best = candidates
                .Where(candidate => !candidates.Any(other => other.IsBetterThan(candidate, argumentArray)))
                .ToArray();

            if (best.Length != 1)
                throw new Exception($"Ambiguous call to '{Name}' between: {string.Join(", ", best.AsEnumerable())}");

            return best[0].Invoke(thisValue, argumentArray);
        }

        private string Name => methods.FirstOrDefault()?.MethodInfo.Name ?? "<unknown>";


        public bool Equals(MethodWrapper? other) => other is not null && methods.SetEquals(other.methods);
        public override bool Equals(IValue? other) => Equals(other as MethodWrapper);
        public override int HashCode { get; }
    }
}

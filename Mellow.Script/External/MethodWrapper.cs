using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.External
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
            IGrouping<int, MethodHelper> paramGroup = methods.GroupBy(method => method.CompareParameters(thisValue, arguments)).OrderByDescending(group => group.Key).First();

            if (paramGroup.Key < 0) throw new Exception("No valid method");
            
            

            IEnumerator<MethodHelper> enumerator = paramGroup.GetEnumerator();

            enumerator.MoveNext();

            MethodHelper method = enumerator.Current;

            if (enumerator.MoveNext())
                throw new Exception("Ambiguous call");

            

            throw new NotImplementedException();
        }


        public bool Equals(MethodWrapper? other) => other is not null && methods.SetEquals(other.methods);
        public override bool Equals(IValue? other) => Equals(other as MethodWrapper);
        public override int HashCode { get; }
    }
}

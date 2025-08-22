using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class TypeSet : IEquatable<TypeSet>, IEnumerable<Type>
    {
        private HashSet<Type> types;
        public TypeSet(IEnumerable<Type> types) 
        {
            this.types = new HashSet<Type>(types);
        }
        public IEnumerable<Type> Types => types.OrderBy(type => type.GetHashCode());

        public bool Equals(TypeSet? other) => other is not null && types.SetEquals(other.types);
        public override bool Equals(object? obj) => Equals(obj as TypeSet);

        public override int GetHashCode()
        {
            IEnumerable<int> hashCodes = types.Select(type => type.GetHashCode()).Order();
            HashCode result = new HashCode();
            foreach (int hashCode in hashCodes)
                result.Add(hashCode);
            return result.ToHashCode();
        }

        public IEnumerator<Type> GetEnumerator()
        {
            foreach(Type type in types)
                yield return type;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public static TypeSet Empty { get; } = new TypeSet(new HashSet<Type>());
    }
}

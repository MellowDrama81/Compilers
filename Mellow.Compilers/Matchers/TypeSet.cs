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

        /// <summary>How many types are in the set. (Without this, LINQ's Count() would enumerate them.)</summary>
        public int Count => types.Count;

        public bool Equals(TypeSet? other) =>
            ReferenceEquals(this, other) ||
            other is not null && GetHashCode() == other.GetHashCode() && types.SetEquals(other.types);
        public override bool Equals(object? obj) => Equals(obj as TypeSet);

        // The set is immutable and is looked up for every parse path, so the hash is worked out once.
        private int? hashCode;

        // Order-independent, since it's a set.
        public override int GetHashCode()
        {
            if (hashCode is int cached) return cached;

            int sum = 0;
            foreach (Type type in types)
                sum += HashCode.Combine(type.GetHashCode());
            hashCode = HashCode.Combine(13, sum);
            return hashCode.Value;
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

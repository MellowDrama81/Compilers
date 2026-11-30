using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class NullValue : IValue, IEquatable<NullValue>
    {
        private NullValue() { }

        public static NullValue Instance { get; } = new NullValue();

        public IValue this[IValue key]
        {
            get { throw new Exception(); }
            set { throw new Exception(); }
        }

        public bool Equals(NullValue? other) => other is not null;
        public override bool Equals(object? obj) => Equals(obj as NullValue);
        public override int GetHashCode() => 0;
        public override string ToString() => "null";

        public bool Equals(IValue? other) => Equals(other as NullValue);
    }
}

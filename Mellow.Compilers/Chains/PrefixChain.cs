using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Chains
{
    public class PrefixChain<T> : IChain<T>
    {
        public PrefixChain(IChain<T> prefix, T value)
        {
            Prefix = prefix;
            Value = value;
        }

        public IChain<T> Prefix { get; }
        public T Value { get; }

        public IEnumerator<T> GetEnumerator() => Prefix.Append(Value).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

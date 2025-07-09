using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Chains
{
    public class EmptyChain<T> : IChain<T>
    {
        private EmptyChain() { }
        public static EmptyChain<T> Instance { get; } = new EmptyChain<T>();

        public IEnumerator<T> GetEnumerator()
        {
            yield break;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

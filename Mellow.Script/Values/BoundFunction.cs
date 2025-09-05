using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class BoundFunction : IFunction
    {
        public BoundFunction() { }

        public IValue this[IValue key] { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public IValue Call(IValue ThisValue, IEnumerable<IValue> arguments)
        {
            throw new NotImplementedException();
        }

        public bool Equals(IValue? other)
        {
            throw new NotImplementedException();
        }
    }
}

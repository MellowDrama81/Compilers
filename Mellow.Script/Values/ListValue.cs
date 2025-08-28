using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Values
{
    public class ListValue : IValue
    {
        private readonly List<IValue> values = new List<IValue>();
        public IValue this[IValue key] { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public bool Equals(IValue? other) => other == this;
    }
}

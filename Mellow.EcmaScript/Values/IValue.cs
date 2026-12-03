using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public interface IValue : IEquatable<IValue>
    {
        IValue this[IValue key] { get; set; }
    }
}

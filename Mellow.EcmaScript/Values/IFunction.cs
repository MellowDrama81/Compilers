using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public interface IFunction : IValue
    {
        IValue Call(IValue ThisValue, IEnumerable<IValue> arguments);
    }
}

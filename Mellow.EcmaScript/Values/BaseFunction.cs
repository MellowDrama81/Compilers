using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Values
{
    public abstract class BaseFunction : BaseValue, IFunction
    {
        public BaseFunction() : base(UndefinedValue.Instance)
        {

        }

        public abstract IValue Call(IValue thisValue, IEnumerable<IValue> arguments);

    }
}

using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public interface IAssignable
    {
        void Assign(IValue context, IValue value);
    }
}

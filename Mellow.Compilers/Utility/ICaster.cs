using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Utility
{
    public interface ICaster
    {
        object Cast(object obj);
        object CastEnumerable(IEnumerable source);
    }
}

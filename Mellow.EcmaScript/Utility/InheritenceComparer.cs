using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Utility
{
    public class InheritenceComparer : IComparer<Type?>
    {
        public int Compare(Type? x, Type? y)
        {
            if (x == y) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            if (x.IsAssignableFrom(y)) return -1;
            if (y.IsAssignableFrom(x)) return 1;
            return 0;
        }
    }
}

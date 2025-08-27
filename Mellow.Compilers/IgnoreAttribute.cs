using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Constructor, AllowMultiple = true, Inherited = true)]
    public class IgnoreAttribute : Attribute
    {
        public IgnoreAttribute(params Type[] patternTypes)
        {
            PatternTypes = new TypeSet(patternTypes);
        }

        public TypeSet PatternTypes { get; }
    }
}

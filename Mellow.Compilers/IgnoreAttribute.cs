using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method | AttributeTargets.Parameter, Inherited = true)]
    public class IgnoreAttribute : Attribute
    {
        private readonly Type[] patternTypes;

        public IgnoreAttribute(params Type[] patternTypes)
        {
            this.patternTypes = new Type[patternTypes.Length];
            Array.Copy(patternTypes, this.patternTypes, patternTypes.Length);
        }

        public IEnumerable<Type> PatternTypes
        {
            get
            {
                foreach (Type patternType in patternTypes)
                    yield return patternType;
            }
        }
    }
}

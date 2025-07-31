using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Parameter)]
    public class PatternAttribute : Attribute
    {
        public PatternAttribute(Type patternType)
        {
            PatternType = patternType;
        }

        public Type PatternType { get; }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Parameter)]
    public class LiteralAttribute : Attribute
    {
        public LiteralAttribute(string value)
        {
            Value = value;
        }

        public string Value { get; }
    }
}

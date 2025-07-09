using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class PatternIdentifier : TokenIdentifier
    {
        public PatternIdentifier(Type type)
        {
            Type = type;
        }

        public Type Type { get; }
    }
}

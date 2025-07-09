using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class LiteralIdentifier : TokenIdentifier
    {
        public LiteralIdentifier(string value)
        {
            Value = value;
        }

        public string Value { get; }
    }
}

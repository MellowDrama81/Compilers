using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public abstract class IgnoreTerminalAttribute : Attribute
    {
        protected IgnoreTerminalAttribute(IgnoreTerminalOptions options)
        {
            Options = options;
        }
        public abstract IEnumerable<TokenIdentifier> Identifiers { get; }
        public IgnoreTerminalOptions Options { get; }
    }
}

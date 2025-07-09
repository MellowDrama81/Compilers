using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public abstract class TerminalAttribute : Attribute
    { 
        public abstract IEnumerable<TokenIdentifier> Identifiers { get; }
    }
}

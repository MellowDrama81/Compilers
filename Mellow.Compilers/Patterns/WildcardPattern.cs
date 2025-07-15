using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class WildcardPattern : Pattern
    {
        public WildcardPattern() { }
        public override IReader CreateReader() => new WildcardReader();
    }
}

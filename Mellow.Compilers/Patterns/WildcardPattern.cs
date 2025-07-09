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
        private WildcardPattern() { }
        public override IReader CreateReader() => new WildcardReader();

        public static WildcardPattern Instance { get; } = new WildcardPattern();
    }
}

using Mellow.Compilers.Readers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class DigitPattern : Pattern
    {
        private DigitPattern() { }
        public override IReader CreateReader() => new DigitReader();

        public static DigitPattern Instance { get; } = new DigitPattern();
    }
}

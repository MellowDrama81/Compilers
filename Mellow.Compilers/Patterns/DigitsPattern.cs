using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class DigitsPattern : RepeatPattern
    {
        public DigitsPattern() : base(Digit)
        {
        }
    }
}

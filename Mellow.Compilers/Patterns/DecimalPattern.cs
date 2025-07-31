using Mellow.Compilers.Matchers;
using Mellow.Compilers.Rules;
using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    public class DecimalPattern : SequencePattern
    {
        public DecimalPattern() : base(Digits.Optional(), '.', Digits) { }
    }
}

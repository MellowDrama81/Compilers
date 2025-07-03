using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class TerminalSetMatcher : AnyMatcher
    {
        public TerminalSetMatcher(IEnumerable<string> terminals) : base(GetMatchers(terminals))
        {
        }

        private static IEnumerable<TerminalMatcher> GetMatchers(IEnumerable<string> terminals)
            => terminals.Select(terminal => new TerminalMatcher(terminal));
    }
}

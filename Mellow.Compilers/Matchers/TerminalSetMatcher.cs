using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Matchers
{
    public class TerminalSetMatcher : AnyMatcher
    {
        public TerminalSetMatcher(IEnumerable<TokenIdentifier> identifiers) : base(GetMatchers(identifiers))
        {
        }

        private static IEnumerable<TerminalMatcher> GetMatchers(IEnumerable<TokenIdentifier> identifiers)
            => identifiers.Select(identifier => new TerminalMatcher(identifier));
    }
}

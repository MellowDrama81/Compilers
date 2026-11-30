using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Patterns
{
    /// <summary>
    /// Matches text that <c>pattern</c> matches but <c>excluded</c> does not, e.g. identifiers that aren't keywords.
    /// </summary>
    public class ExceptPattern : Pattern
    {
        public ExceptPattern(Pattern pattern, Pattern excluded) : base(ExceptMatcher.Create(pattern.Matcher, excluded.Matcher)) { }
    }
}

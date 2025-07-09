using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = true)]
    public class LiteralAttribute : TerminalAttribute
    {
        string[] values;

        public LiteralAttribute(params string[] values)
        {
            this.values = values;
        }

        public IEnumerable<string> Values
        {
            get
            {
                foreach(string value in values)
                    yield return value;
            }
        }

        public override IEnumerable<TokenIdentifier> Identifiers => values.Select(value => new LiteralIdentifier(value));
    }
}

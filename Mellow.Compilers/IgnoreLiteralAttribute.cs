using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Constructor | AttributeTargets.Parameter, AllowMultiple = true)]
    public class IgnoreLiteralAttribute : IgnoreTerminalAttribute
    {
        string[] values;

        public IgnoreLiteralAttribute(IgnoreTerminalOptions options, params string[] values) : base(options)
        {
            this.values = values;
        }

        public IgnoreLiteralAttribute(params string[] values) : base(IgnoreTerminalOptions.All)
        {
            this.values = values;
        }

        public IEnumerable<string> Values
        {
            get
            {
                foreach (string value in values)
                    yield return value;
            }
        }

        public override IEnumerable<TokenIdentifier> Identifiers => values.Select(value => new LiteralIdentifier(value));
    }
}

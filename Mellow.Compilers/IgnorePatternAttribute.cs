using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Constructor | AttributeTargets.Parameter, AllowMultiple = true)]
    public class IgnorePatternAttribute : IgnoreTerminalAttribute
    {
        private readonly Type[] types;

        public IgnorePatternAttribute(IgnoreTerminalOptions options, params Type[] types) : base(options)
        {
            this.types = types;
        }

        public IgnorePatternAttribute(params Type[] types) : base(IgnoreTerminalOptions.All)
        {
            this.types = types;
        }
        public IEnumerable<Type> Types
        {
            get
            {
                foreach (Type type in types)
                    yield return type;
            }
        }

        public override IEnumerable<TokenIdentifier> Identifiers => Types.Select(type => new PatternIdentifier(type));
    }
}

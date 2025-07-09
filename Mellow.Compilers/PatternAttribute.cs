using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = true)]
    public class PatternAttribute : TerminalAttribute
    {
        private readonly Type[] types;
        public PatternAttribute(params Type[] types)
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

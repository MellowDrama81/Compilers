using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Variable : IAssignableResolvable
    {
        public Variable([Pattern(typeof(Patterns.Identifier))] Token identifier)
        {
            Identifier = identifier;
            Key = new StringValue(identifier.Value);
        }

        public Token Identifier { get; }
        public StringValue Key { get; }

        public void Assign(IValue context, IValue value) => context[Key] = value;
        public IValue Resolve(IValue context) => context[Key];
    }
}

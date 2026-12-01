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
    public class Variable : IFactor, IAssignableResolvable, IAssignmentTarget
    {
        [Nonterminal]
        public Variable(Token<Patterns.Identifier> identifier)
        {
            Identifier = identifier;
            Key = identifier.Value;
        }

        public Token Identifier { get; }
        public string Key { get; }

        public void Assign(Context context, IValue value) => context[Key] = value;
        public IValue Resolve(Context context) => context[Key];

        public override string ToString() => Key;
    }
}

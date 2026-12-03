using Mellow.Compilers;
using Mellow.Compilers.Patterns;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript
{
    public class Variable : IFactor, IAssignableResolvable, IAssignmentTarget, INewCallee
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

        public IValue Update(Context context, Func<IValue, IValue?> compute)
        {
            IValue current = context[Key];
            IValue? updated = compute(current);
            if (updated is null) return current;
            context[Key] = updated;
            return updated;
        }

        public override string ToString() => Key;
    }
}

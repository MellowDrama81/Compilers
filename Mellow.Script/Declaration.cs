using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Declaration : ExecutableResolvable, IAssignable
    {
        [Nonterminal]
        public Declaration([Literal("var")] Token var, [Pattern(typeof(Patterns.Identifier))]Token name)
        {
            Var = var;
            Name = name;
        }

        public Token Var { get; }
        public Token Name { get; }

        public void Assign(Context context, IValue value)
        {
            context.Add(Name.Value, value);
        }

        public override IValue Resolve(Context context)
        {
            IValue value = UndefinedValue.Instance;
            context.Add(Name.Value, value);
            return value;
        }
    }
}

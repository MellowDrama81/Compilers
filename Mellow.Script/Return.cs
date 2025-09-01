using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Return : IExecutable
    {
        [Nonterminal]
        public Return([Literal("return")]Token keyword, IResolvable source)
        {
            Keyword = keyword;
            Source = source;
        }

        public Token Keyword { get; }
        public IResolvable Source { get; }

        public void Execute(Context context)
        {
            IValue value = Source.Resolve(context);
            context.Return = value;
        }
    }
}

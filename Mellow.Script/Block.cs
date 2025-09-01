using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Block : IBlock
    {
        [Nonterminal]
        public Block([Literal("{")] Token left, IEnumerable<IBlock> children, [Literal("}")] Token right)
        {
            Children = children.ToArray().AsReadOnly();
            Left = left;
            Right = right;
        }

        public Token Left { get; }
        public Token Right { get; }

        public IReadOnlyCollection<IBlock> Children { get; }

        public void Run(Context context)
        {
            Context innerContext = new Context(context);
            foreach (IBlock child in Children)
            {
                child.Run(innerContext);
                if(innerContext.Return is not null)
                {
                    context.Return = innerContext.Return;
                    return;
                }
            }                
        }
    }
}

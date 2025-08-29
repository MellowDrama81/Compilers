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
        private readonly IBlock[] children;

        [Nonterminal]
        public Block([Literal("{")] Token left, IEnumerable<IBlock> children, [Literal("}")] Token right)
        {
            this.children = children.ToArray();
            Left = left;
            Right = right;
        }

        public Token Left { get; }
        public Token Right { get; }

        public IEnumerable<IBlock> Children 
        {
            get
            {
                for(int i=0; i< children.Length; i++)
                    yield return children[i];
            }
        }

        public int Length => children.Length;
        public IBlock GetStatement(int index) => children[index];

        public void Run(Context context)
        {
            Context innerContext = new Context(context);
            foreach (IBlock child in children)
                child.Run(innerContext);
        }
    }
}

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
        private readonly Statement[] statements;

        [Nonterminal]
        public Block([Literal("{")] Token left, IEnumerable<Statement> statements, [Literal("}")] Token right)
        {
            this.statements = statements.ToArray();
            Left = left;
            Right = right;
        }

        public Token Left { get; }
        public Token Right { get; }

        public IEnumerable<Statement> Statements 
        {
            get
            {
                for(int i=0; i<statements.Length; i++)
                    yield return statements[i];
            }
        }

        public int Length => statements.Length;
        public Statement GetStatement(int index) => statements[index];

        public void Run(Context context)
        {
            Context innerContext = new Context(context);
            foreach (Statement statement in statements)
                statement.Run(innerContext);
        }
    }
}

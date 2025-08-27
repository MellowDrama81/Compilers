using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Block
    {
        private readonly Statement[] statements;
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
    }
}

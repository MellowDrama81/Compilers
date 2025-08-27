using Mellow.Compilers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script
{
    public class Statement : ISourceNode
    {
        [Nonterminal]
        public Statement(IExecutable executable, [Literal(";")]Token end)
        {
            Executable = executable;
            End = end;
        }

        public IExecutable Executable { get; }
        public Token End { get; }
    }
}

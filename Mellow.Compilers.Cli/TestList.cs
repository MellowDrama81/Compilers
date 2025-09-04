using Mellow.Compilers.Patterns;
using Mellow.Script;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Cli
{
    public class TestList : ISourceNode
    {
        [Nonterminal]
        public TestList([Separator(",")]IEnumerable<Token<Mellow.Script.Patterns.Identifier>> items)
        {
            Items = items;
        }

        public IEnumerable<Token<Script.Patterns.Identifier>> Items { get; }
    }
}

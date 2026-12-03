using Mellow.Compilers.Patterns;
using Mellow.EcmaScript;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Identifier = Mellow.EcmaScript.Patterns.Identifier;

namespace Mellow.Compilers.Cli
{
    public class TestList : ISourceNode
    {
        [Nonterminal]
        public TestList([Separator(",")]IEnumerable<Token<Identifier>> items)
        {
            Items = items;
        }

        public IEnumerable<Token<Identifier>> Items { get; }
    }
}

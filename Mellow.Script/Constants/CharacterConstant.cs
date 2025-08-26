using Mellow.Compilers;
using Mellow.Script.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Script.Constants
{
    public class CharacterConstant : SourceNode, IResolvable
    {
        [Nonterminal]
        public CharacterConstant([Pattern(typeof(Patterns.Character))] Token source)
        {
            Source = source;
            Value = new CharacterValue(source.Value.Substring(1, source.Value.Length - 2).Unescape().FirstOrDefault());
        }

        public Token Source { get; }

        public CharacterValue Value { get; }

        public IValue Resolve(IValue context) => Value;
    }
}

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
    public class CharacterConstant : IConstant
    {
        [Nonterminal]
        public CharacterConstant(Token<Patterns.Character> source)
        {
            Source = source;
            Value = new CharacterValue(source.Value.Substring(1, source.Value.Length - 2).Unescape().FirstOrDefault());
        }

        public Token Source { get; }

        /// <summary>The literal as written, as error messages show it.</summary>
        public override string ToString() => Source.Value;

        public CharacterValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Constants
{
    public class UndefinedConstant : IConstant
    {
        [Nonterminal]
        public UndefinedConstant([Keyword("undefined")] Token source)
        {
            Source = source;
        }

        public Token Source { get; }

        /// <summary>The literal as written, as error messages show it.</summary>
        public override string ToString() => Source.Value;

        public IValue Resolve(Context context) => UndefinedValue.Instance;
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Values;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript.Constants
{
    public class StringConstant : IConstant
    {
        [Nonterminal]
        public StringConstant(Token<Patterns.String> source)
        {
            Source = source;
            Value = new StringValue(source.Value.Substring(1, source.Value.Length - 2).Unescape());
        }

        /// <summary><c>'abc'</c>, which is the same as <c>"abc"</c>.</summary>
        [Nonterminal]
        public StringConstant(Token<Patterns.SingleQuotedString> source)
        {
            Source = source;
            Value = new StringValue(source.Value.Substring(1, source.Value.Length - 2).Unescape());
        }

        public Token Source { get; }

        /// <summary>The literal as written, as error messages show it.</summary>
        public override string ToString() => Source.Value;

        public StringValue Value { get; }

        public IValue Resolve(Context context) => Value;
    }
}

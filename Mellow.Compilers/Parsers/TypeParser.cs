using Mellow.Compilers.Rules;
using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class TypeParser : BaseParser
    {
        private ClassParser[]? parsers;
        public TypeParser(Type type)
        {
            Type = type;
            parsers = null;
        }

        public Type Type { get; }

        protected override IEnumerable<BaseParser> Children => parsers!.Where(parser => parser.Status != ParserStatus.Invalid);

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers is null)
                parsers = GetParsers(context).ToArray();
        }

        public IEnumerable<ClassParser> GetParsers(ParserContext context) => 
            ParserHelpers.GetNonterminalImplementations(Type).Select(context.GetClassParser);


        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser=>parser.Status == ParserStatus.Complete))
                return ParserStatus.Complete;

            if(parsers!.Any(parsers=>parsers.Status == ParserStatus.Valid))
                return ParserStatus.Valid;

            return ParserStatus.Invalid;
        }

        protected override void Write(char character)
        {
        }

        protected override object ReadValue()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            BaseParser? completeParser = Chosen;

            if (completeParser is null) throw new Exception("Not complete");

            return completeParser.Read();
        }

        /// <summary>
        /// The complete alternative to read: one with no condition on what follows if there is one, so the value read
        /// is never one whose condition fails while another alternative's holds.
        /// </summary>
        private BaseParser? Chosen
        {
            get
            {
                if (parsers is null) return null;

                BaseParser? conditional = null;
                foreach (BaseParser parser in parsers)
                {
                    if (parser.Status != ParserStatus.Complete) continue;
                    if (parser.Lookahead is null) return parser;
                    conditional ??= parser;
                }
                return conditional;
            }
        }

        protected override Rule? DetermineLookahead() => Chosen?.Lookahead;

        public override string ToString() => Type.Name;

    }
}

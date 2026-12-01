using Mellow.Compilers.Rules;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class ClassParser : BaseParser
    {
        private ConstructorParser[] parsers;
        public ClassParser(Type type)
        {
            Type = type;
            parsers = GetParsers(type, GetConstructors(type)).ToArray();
        }

        private static IEnumerable<ConstructorParser> GetParsers(Type type, IEnumerable<ConstructorInfo> constructors)
            => constructors.Select(constructor => new ConstructorParser(type, constructor));

        private static IEnumerable<ConstructorInfo> GetConstructors(Type type) => ParserHelpers.GetNonterminalConstructors(type);

        public Type Type { get; }

        protected override IEnumerable<BaseParser> Children => parsers.Where(parser => parser.Status != ParserStatus.Invalid);

        protected override void PrepareChildren(ref ParserContext context)
        {
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers.Any(parser => parser.Status == ParserStatus.Complete))
                return ParserStatus.Complete;

            if (parsers.Any(parsers => parsers.Status == ParserStatus.Valid))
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

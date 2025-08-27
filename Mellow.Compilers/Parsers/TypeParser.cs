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

        public override object Read()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            BaseParser? completeParser = parsers?.FirstOrDefault(parser => parser.Status == ParserStatus.Complete);

            if (completeParser is null) throw new Exception("Not complete");

            return completeParser.Read();
        }

        public override string ToString() => Type.Name;

    }
}

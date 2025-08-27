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

        private static IEnumerable<ConstructorInfo> GetConstructors(Type type) => type.GetConstructors()
            .Where(constructor => constructor.GetCustomAttribute<NonterminalAttribute>() is not null);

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

        public override object Read()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            BaseParser? completeParser = parsers.FirstOrDefault(parser => parser.Status == ParserStatus.Complete);

            if (completeParser is null) throw new Exception("Not complete");

            return completeParser.Read();
        }

        public override string ToString() => Type.Name;

    }
}

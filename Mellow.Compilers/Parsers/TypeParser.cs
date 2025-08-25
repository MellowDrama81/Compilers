using Mellow.Compilers.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class TypeParser : BaseParser
    {
        private BaseParser[] parsers;
        private TypeSet ignore;
        public TypeParser(Type type, TypeSet ignore)
        {
            Type = type;

            IgnoreAttribute? ignoreAttribute = type.GetCustomAttribute<IgnoreAttribute>();
            this.ignore = ignoreAttribute?.PatternTypes ?? ignore;

            parsers = GetMatchers(type, ignore).ToArray();
        }

        private static IEnumerable<ConstructorParser> GetMatchers(Type type, TypeSet ignore)
        {
            ConstructorInfo[] constructors = type.GetConstructors();

            foreach (ConstructorInfo constructor in constructors)
            {
                NonterminalAttribute? nonterminalAttribute = constructor.GetCustomAttribute<NonterminalAttribute>();
                if (nonterminalAttribute is not null)
                    yield return new ConstructorParser(constructor, ignore);
            }
        }

        public Type Type { get; }

        protected override IEnumerable<BaseParser> Children => parsers.Where(parser => parser.Status != ParserStatus.Invalid);

        protected override void PrepareChildren(ref ParserContext context)
        {
            if(ignore is not null)
                context = context.WithIgnore(ignore);
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers.Any(parser=>parser.Status == ParserStatus.Complete))
                return ParserStatus.Complete;

            if(parsers.Any(parsers=>parsers.Status == ParserStatus.Valid))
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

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
        public TypeParser(Type type)
        {
            this.parsers = GetMatchers(type).ToArray();
        }

        private static IEnumerable<ConstructorParser> GetMatchers(Type type)
        {
            ConstructorInfo[] constructors = type.GetConstructors();

            foreach (ConstructorInfo constructor in constructors)
            {
                NonterminalAttribute? nonterminalAttribute = constructor.GetCustomAttribute<NonterminalAttribute>();
                if (nonterminalAttribute is not null)
                    yield return new ConstructorParser(constructor);
            }
        }

        public override bool Valid => parsers.Any();

        public override bool Complete => parsers.Any(parser => parser.Complete);

        protected override void Update(ParserGeneration generation, SourceCharacter character)
        {
            foreach (BaseParser matcher in parsers)
                matcher.Write(generation, character);

            parsers = parsers.Where(parser => parser.Valid).ToArray();
        }

        public override object Read()
        {
            BaseParser? completeParser = parsers.FirstOrDefault(parser => parser.Complete);

            if (completeParser is null) throw new Exception("Not complete");

            return completeParser.Read();
        }
    }
}

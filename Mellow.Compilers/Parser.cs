using Mellow.Compilers.Matchers;
using Mellow.Compilers.Parsers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class Parser<T>
    {
        private int count = 0;
        private readonly MatcherSource matcherSource = new MatcherSource();

        TypeParser? parser = null;

        public void Write(char value)
        {
            ParserGeneration generation = new ParserGeneration(matcherSource, count);
            if (parser is null)
                parser = generation.GetParser(typeof(T));

            parser.Write(generation, new SourceCharacter(count, value));

            count++;
        }

        public T Read()
        {
            if (parser is null || !parser.Complete)
                throw new Exception("Not complete");

            return (T)parser.Read();
        }
    }
}

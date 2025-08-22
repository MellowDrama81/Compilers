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
            ParserGeneration parserGeneration = new ParserGeneration(count, value);
            ParserContext context = new ParserContext(matcherSource, parserGeneration);
            if (parser is null)
                parser = parserGeneration.GetParser(typeof(T));

            parser.Prepare(context);
            parser.Write(context);
            
            count++;
        }

        public T Read()
        {
            if (parser?.Status != ParserStatus.Complete)
                throw new Exception("Not complete");

            return (T)parser.Read();
        }
    }
}

using Mellow.Compilers.Matchers;
using Mellow.Compilers.Parsers;
using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public static class Parser
    {
        public static T Parse<T>(string source) => Parser<T>.Parse(source);
    }

    public class Parser<T>
    {
        private int count = 0;
        private readonly MatcherSource matcherSource = new MatcherSource();

        BaseParser? parser = null;

        public void Write(char value)
        {
            ParserContext context = new ParserContext(matcherSource, count, value);
            if (parser is null)
                parser = context.GetTypeParser(typeof(T));

            parser.Prepare(context);
            parser.Write(context);
            context.SettleStatuses();
            
            count++;
        }

        public void Write(string source)
        {
            foreach(char value in source)
                Write(value);
        }

        public T Read()
        {
            if (parser?.Status != ParserStatus.Complete)
                throw new Exception("Not complete");

            return (T)parser.Read();
        }

        public static T Parse(string source)
        {
            Parser<T> parser = new Parser<T>();
            parser.Write(source);
            return parser.Read();
        }
    }
}

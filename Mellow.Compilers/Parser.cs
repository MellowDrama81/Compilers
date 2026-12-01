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
        private char previous = '\0';

        /// <summary>
        /// How many parser steps (one parser handling one character) the input so far has taken. For tests that check
        /// the work per character stays constant as input grows, which is steadier than timing.
        /// </summary>
        internal long Steps { get; private set; }

        /// <summary>How many parse paths the input so far has kept alive, summed over its characters (see <see cref="ParserContext.Paths"/>).</summary>
        internal long Paths { get; private set; }

        private readonly MatcherSource matcherSource = new MatcherSource();

        BaseParser? parser = null;

        public void Write(char value)
        {
            ParserContext context = new ParserContext(matcherSource, count, value, previous);
            previous = value;
            if (parser is null)
                parser = context.GetTypeParser(typeof(T));

            parser.Prepare(context);
            parser.Write(context);
            context.SettleStatuses();
            Steps += context.Written.Count;
            Paths += context.Paths;
            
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

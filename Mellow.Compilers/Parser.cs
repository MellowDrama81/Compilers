using Mellow.Compilers.Matchers;
using Mellow.Compilers.Parsers;
using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public static class Parser
    {
        public static T Parse<T>(string source) => Parser<T>.Parse(source);

        public static T Parse<T>(string source, ParseOptions options) => Parser<T>.Parse(source, options);
    }

    public class Parser<T>
    {
        private static readonly ITokenGrammar<T>? tokenGrammar = LoadTokenGrammar();

        private static ITokenGrammar<T>? LoadTokenGrammar()
        {
            var attribute = typeof(T).GetCustomAttribute<TokenGrammarAttribute>();
            if (attribute is null) return null;
            return Activator.CreateInstance(attribute.Definition, nonPublic: true) as ITokenGrammar<T>
                ?? throw new InvalidOperationException($"{attribute.Definition} must implement {typeof(ITokenGrammar<T>)}.");
        }

        private int count = 0;
        private char previous = '\0';
        private int line = 1, column = 1;

        /// <summary>The line of the last character written that isn't whitespace, for <see cref="SameLineAttribute"/>.</summary>
        private int previousLine;

        /// <summary>Where the input stops being valid, once it has: every parse path died at this character.</summary>
        private ParseException? failure;

        /// <summary>Just after the last character that wasn't whitespace, where an incomplete input ends.</summary>
        private (int Index, int Line, int Column) end = (0, 1, 1);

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
            // Once every path has died, no more input can make it valid, so there's nothing to do.
            if (failure is not null) return;

            ParserContext context = new ParserContext(matcherSource, count, line, column, value, previous, previousLine);
            previous = value;
            if (parser is null)
                parser = context.GetTypeParser(typeof(T));

            parser.Prepare(context);
            parser.Write(context);
            context.SettleStatuses();
            Steps += context.Written.Count;
            Paths += context.Paths;

            if (parser.Status == ParserStatus.Invalid)
                failure = ParseException.Unexpected(value, count, line, column);

            count++;
            if (value == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
            if (!char.IsWhiteSpace(value))
            {
                end = (count, line, column);
                previousLine = line;
            }
        }

        public void Write(string source)
        {
            foreach(char value in source)
                Write(value);
        }

        /// <summary>
        /// The value parsed from the input so far. Throws a <see cref="ParseException"/>, saying where, if the input isn't
        /// a complete <typeparamref name="T"/>: at the first character no parse path could take, or at the end of the
        /// input if it stopped too soon.
        /// </summary>
        public T Read()
        {
            if (failure is not null) throw failure;
            if (parser?.Status != ParserStatus.Complete)
                throw ParseException.EndOfInput(end.Index, end.Line, end.Column);

            return (T)parser.Read();
        }

        public static T Parse(string source) => Parse(source, null);

        public static T Parse(string source, ParseOptions? options)
        {
            if (tokenGrammar is not null) return tokenGrammar.Create(source, options).Parse();
            if (options is not null)
                throw new ArgumentException("This root does not define a token grammar.", nameof(options));
            Parser<T> parser = new Parser<T>();
            parser.Write(source);
            return parser.Read();
        }
    }
}

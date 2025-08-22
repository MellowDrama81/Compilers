using Mellow.Compilers.Chains;
using Mellow.Compilers.Matchers;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class ConstructorParser : BaseParser
    {
        private readonly ParameterInfo[] parameters;
        private IndexedParser[]? parsers;

        public ConstructorParser(ConstructorInfo constructor)
        {
            Constructor = constructor;
            parameters = constructor.GetParameters();
            parsers = null;
        }

        public ConstructorInfo Constructor { get; }

        protected override IEnumerable<BaseParser> Children => parsers!.Select(parser => parser.Parser);

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers == null)
            {
                parsers = new IndexedParser[] { new IndexedParser(EmptyChain<object>.Instance, 0, context.GetParser(parameters[0])) };
            }
            else
            {
                parsers = GetParsers(parsers, context).ToArray();
            }
        }


        protected override void Write(char character)
        {
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser => parser.Status == ParserStatus.Complete && parser.Index == parameters.Length - 1))
                return ParserStatus.Complete;
            if(parsers!.Any(parser => parser.Status != ParserStatus.Invalid))
                return ParserStatus.Valid;
            return ParserStatus.Invalid;
        }

        private IEnumerable<IndexedParser> GetParsers(IEnumerable<IndexedParser> parsers, ParserContext context)
        {
            foreach (IndexedParser parser in parsers)
            {
                if (parser.Status != ParserStatus.Invalid)
                {
                    yield return parser;

                    int nextIndex = parser.Index + 1;
                    if (parser.Status == ParserStatus.Complete && nextIndex < parameters.Length)
                        yield return new IndexedParser(parser.ReadAll(), nextIndex, context.GetParser(parameters[nextIndex]));
                }
            }
        }
                
        public override object Read()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            IndexedParser? completeMatcher = parsers?.FirstOrDefault(matcher => matcher.Status == ParserStatus.Complete && matcher.Index == parameters.Length - 1);

            if (completeMatcher is null) throw new Exception("Not complete");

            object[] parameterValues = completeMatcher.ReadAll().ToArray();

            return Constructor.Invoke(parameterValues);
        }

        private class IndexedParser
        {
            public IndexedParser(IChain<object> prefix, int index, BaseParser parser)
            {
                Prefix = prefix;
                Index = index;
                Parser = parser;
            }

            public IChain<object> Prefix { get; }
            public int Index { get; }
            public BaseParser Parser { get; }
            public ParserStatus Status => Parser.Status;
            public IChain<object> ReadAll() => new PrefixChain<object>(Prefix, Parser.Read());
        }

        public override string ToString() => $"{Constructor.DeclaringType?.Name}({String.Join(",", parameters.Select(p => p.ParameterType.Name))})";
    }
}

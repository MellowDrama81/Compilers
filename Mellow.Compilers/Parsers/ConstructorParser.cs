using Mellow.Compilers.Chains;
using Mellow.Compilers.Extensions;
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
        private TypeSet ignore;

        public ConstructorParser(Type type, ConstructorInfo constructor)
        {
            IgnoreAttribute? ignoreAttribute = 
                constructor.GetCustomAttribute<IgnoreAttribute>() ?? 
                type.GetCustomAttribute<IgnoreAttribute>();

            ignore = ignoreAttribute?.PatternTypes ?? TypeSet.Empty;

            Type = type;
            Constructor = constructor;

            parameters = constructor.GetParameters();
            parsers = null;
        }

        public Type Type { get; }
        public ConstructorInfo Constructor { get; }

        protected override IEnumerable<BaseParser> Children => parsers!.Select(parser => parser.Parser);

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers == null)
            {
                parsers = GetInitialParsers(context).ToArray();
            }
            else
            {
                parsers = GetParsers(parsers, context).ToArray();
            }
        }

        private IEnumerable<IndexedParser> GetInitialParsers(ParserContext context)
        {
            if (ignore.Count() > 0)
                yield return new IndexedParser(EmptyChain<object>.Instance, 0, context.GetIgnoreParser(ignore), true);

            yield return new IndexedParser(EmptyChain<object>.Instance, 0, context.GetParser(parameters[0]), false);
        }

        protected override void Write(char character)
        {
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser => parser.Status == ParserStatus.Complete && parser.NextIndex == parameters.Length))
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

                    if (parser.Status == ParserStatus.Complete)
                    {
                        int nextIndex = parser.NextIndex;

                        if (!parser.Ignore && ignore.Count() > 0)
                            yield return new IndexedParser(parser.ReadAll(), nextIndex, context.GetIgnoreParser(ignore), true);

                        if (nextIndex < parameters.Length)
                            yield return new IndexedParser(parser.ReadAll(), nextIndex, context.GetParser(parameters[nextIndex]), false);
                    }
                }
            }
        }
                
        public override object Read()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            IndexedParser? completeMatcher = parsers?
                .FirstOrDefault(matcher => matcher.Status == ParserStatus.Complete && matcher.NextIndex == parameters.Length);

            if (completeMatcher is null) throw new Exception("Not complete");

            object[] parameterValues = completeMatcher.ReadAll().ToArray();

            return Constructor.Invoke(parameterValues);
        }
                
        private class IndexedParser
        {
            public IndexedParser(IChain<object> prefix, int index, BaseParser parser, bool ignore)
            {
                Prefix = prefix;
                Index = index;
                Parser = parser;
                Ignore = ignore;
            }

            public IChain<object> Prefix { get; }
            public int Index { get; }
            public int NextIndex => Ignore ? Index : Index+1;
            public BaseParser Parser { get; }
            public bool Ignore { get; }

            public ParserStatus Status => Parser.Status;
            public IChain<object> ReadAll() => Ignore ? Prefix : new PrefixChain<object>(Prefix, Parser.Read());
        }

        public override string ToString() => $"{Constructor.DeclaringType?.Name}({String.Join(",", parameters.Select(p => p.ParameterType.Name))})";
    }
}

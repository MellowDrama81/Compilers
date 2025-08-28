using Mellow.Compilers.Chains;
using Mellow.Compilers.Matchers;
using Mellow.Compilers.Utility;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class EnumerableParser : BaseParser
    {
        private PrefixedParser[]? parsers;
        private readonly TypeSet ignore;

        private readonly ICaster caster;

        public EnumerableParser(Type type, TypeSet ignore)
        {
            Type = type;
            this.ignore = ignore;
            caster = Caster.GetCaster(type);
        }

        public Type Type { get; }

        protected override IEnumerable<BaseParser> Children => parsers!.Where(parser => parser.Status != ParserStatus.Invalid).Select(parser => parser.Parser);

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

        private IEnumerable<PrefixedParser> GetInitialParsers(ParserContext context)
        {
            if (ignore.Count() > 0)
                yield return new PrefixedParser(EmptyChain<object>.Instance, context.GetIgnoreParser(ignore), true);

            yield return new PrefixedParser(EmptyChain<object>.Instance, context.GetClassParser(Type), false);
        }

        private IEnumerable<PrefixedParser> GetParsers(IEnumerable<PrefixedParser> parsers, ParserContext context)
        {
            foreach (PrefixedParser parser in parsers)
            {
                if (parser.Status != ParserStatus.Invalid)
                {
                    yield return parser;

                    if (parser.Status == ParserStatus.Complete)
                    {
                        if (!parser.Ignore && ignore.Count() > 0)
                            yield return new PrefixedParser(parser.ReadAll(), context.GetIgnoreParser(ignore), true);

                        yield return new PrefixedParser(parser.ReadAll(), context.GetTypeParser(Type), false);
                    }
                }
            }
        }

        protected override void Write(char character)
        {
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser => parser.Status == ParserStatus.Complete))
                return ParserStatus.Complete;

            if(parsers!.Any(parser => parser.Status == ParserStatus.Valid))
                return ParserStatus.Valid;

            return ParserStatus.Invalid;
        }

        public override object Read()
        {
            PrefixedParser? completeParser = parsers?
                .FirstOrDefault(matcher => matcher.Status == ParserStatus.Complete);

            if (completeParser is null) throw new Exception("Not complete");

            return caster.CastEnumerable(completeParser.ReadAll());
        }

        private class PrefixedParser
        {
            public PrefixedParser(IChain<object> prefix, BaseParser parser, bool ignore)
            {
                Prefix = prefix;
                Parser = parser;
                Ignore = ignore;
            }

            public IChain<object> Prefix { get; }
            public BaseParser Parser { get; }
            public bool Ignore { get; }

            public ParserStatus Status => Parser.Status;
            public IChain<object> ReadAll() => Ignore ? Prefix : new PrefixChain<object>(Prefix, Parser.Read());
        }

    }
}

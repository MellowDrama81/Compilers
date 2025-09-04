//using Mellow.Compilers.Chains;
//using Mellow.Compilers.Extensions;
//using Mellow.Compilers.Matchers;
//using Mellow.Compilers.Utility;
//using System;
//using System.Collections.Generic;
//using System.Linq;
//using System.Linq.Expressions;
//using System.Reflection.Emit;
//using System.Text;
//using System.Threading.Tasks;

//namespace Mellow.Compilers.Parsers
//{
//    public class EnumerableParser : BaseParser
//    {
//        private PrefixedParser[]? parsers;
        

//        private readonly ICaster caster;

//        public EnumerableParser(Type type, string? separator, TypeSet ignore)
//        {
//            Type = type;
//            Separator = separator;
//            this.Ignore = ignore;
//            caster = Caster.GetCaster(type);
//        }

//        public Type Type { get; }
//        public string? Separator { get; }
//        public TypeSet Ignore { get; }

//        protected override IEnumerable<BaseParser> Children => parsers!.Where(parser => parser.Status != ParserStatus.Invalid).Select(parser => parser.Parser);

//        protected override void PrepareChildren(ref ParserContext context)
//        {
//            if (parsers == null)
//            {
//                parsers = GetInitialParsers(context).ToArray();
//            }
//            else
//            {
//                parsers = GetParsers(parsers, context).ToArray();
//            }
//        }

//        private IEnumerable<PrefixedParser> GetInitialParsers(ParserContext context)
//        {
//            if (Ignore.Count() > 0)
//                yield return new BeforeItemParser(this, EmptyChain<object>.Instance, context, true);

//            yield return new ItemParser(this, EmptyChain<object>.Instance, context);
//        }

//        private IEnumerable<PrefixedParser> GetParsers(IEnumerable<PrefixedParser> parsers, ParserContext context)
//            => parsers.SelectMany(parser => parser.GetNextGeneration(context));

//        protected override void Write(char character)
//        {
//        }

//        protected override ParserStatus DetermineStatus()
//        {
//            if (parsers!.Any(parser => parser.Status == ParserStatus.Complete))
//                return ParserStatus.Complete;

//            if(parsers!.Any(parser => parser.Status == ParserStatus.Valid))
//                return ParserStatus.Valid;

//            return ParserStatus.Invalid;
//        }

//        public override object Read()
//        {
//            PrefixedParser? completeParser = parsers?
//                .FirstOrDefault(parser => parser.EnumerableComplete);

//            if (completeParser is null) throw new Exception("Not complete");

//            return caster.CastEnumerable(completeParser.Read());
//        }

//        private BaseParser CreateIgnoreParser(ParserContext context) => context.GetIgnoreParser(Ignore);
//        private BaseParser CreateSeparatorParser(ParserContext context) => context.GetLiteralParser(Separator!);
//        private BaseParser CreateItemParser(ParserContext context) => context.GetTypeParser(Type);

//        private abstract class PrefixedParser
//        {
//            public PrefixedParser(EnumerableParser parent, IChain<object> prefix, BaseParser parser, bool end)
//            {
//                Parent = parent;
//                Prefix = prefix;
//                Parser = parser;
//                End = end;
//            }

//            public EnumerableParser Parent { get; }
//            public IChain<object> Prefix { get; }
//            public BaseParser Parser { get; }
//            public bool End { get; }

//            public ParserStatus Status => Parser.Status;

//            public bool EnumerableComplete => End && Status == ParserStatus.Complete;

//            public abstract IChain<object> Read();

//            protected abstract IEnumerable<PrefixedParser> GetNext(ParserContext context);
//            public IEnumerable<PrefixedParser> GetNextGeneration(ParserContext context)
//            {
//                if (Parser.Status == ParserStatus.Invalid) return Enumerable.Empty<PrefixedParser>();
//                if (Parser.Status == ParserStatus.Complete) return GetNext(context).Prepend(this);
//                return this.Yield();
//            }
//        }

//        private abstract class IgnoreParser : PrefixedParser
//        {
//            public IgnoreParser(EnumerableParser parent, IChain<object> prefix, ParserContext context, bool end)
//                : base(parent, prefix, parent.CreateIgnoreParser(context), end) { }

//            public override IChain<object> Read() => Prefix;
//        }

//        private class BeforeItemParser : IgnoreParser
//        {
//            public BeforeItemParser(EnumerableParser parent, IChain<object> prefix, ParserContext context, bool end)
//                : base(parent, prefix, context, end)
//            {
//            }

//            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
//            {
//                yield return new ItemParser(Parent, Prefix, context);              
//            }
//        }

//        private class BeforeSeparatorParser : IgnoreParser
//        {
//            public BeforeSeparatorParser(EnumerableParser parent, IChain<object> prefix, ParserContext context) 
//                : base(parent, prefix, context, true)
//            {
//            }

//            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
//            {
//                yield return new SeparatorParser(Parent, Prefix, context);
//            }
//        }

//        private class SeparatorParser : PrefixedParser
//        {
//            public SeparatorParser(EnumerableParser parent, IChain<object> prefix, ParserContext context) 
//                : base(parent, prefix, parent.CreateSeparatorParser(context), false)
//            {
//            }

//            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
//            {
//                if(Parent.Ignore.Count() > 0) yield return new BeforeItemParser(Parent, Prefix, context, false);
//                yield return new ItemParser(Parent, Prefix, context);
//            }

//            public override IChain<object> Read() => throw new Exception("Not Complete");
//        }

//        private class ItemParser : PrefixedParser
//        {
//            public ItemParser(EnumerableParser parent, IChain<object> prefix, ParserContext context) : base(parent, prefix, parent.CreateItemParser(context), true)
//            {
//            }

//            public override IChain<object> Read() => new PrefixChain<object>(Prefix, Parser.Read());

//            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
//            {
//                IChain<object> nextPrefix = Read();
//                if (Parent.Separator is null)
//                {
//                    if (Parent.Ignore.Count() > 0) yield return new BeforeItemParser(Parent, nextPrefix, context, true);
//                    yield return new ItemParser(Parent, nextPrefix, context);
//                }
//                else
//                {
//                    if (Parent.Ignore.Count() > 0) yield return new BeforeSeparatorParser(Parent, nextPrefix, context);
//                    yield return new SeparatorParser(Parent, nextPrefix, context);
//                }               
//            }
//        }

//    }
//}

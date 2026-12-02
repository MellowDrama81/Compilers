using Mellow.Compilers.Rules;
using Mellow.Compilers.Chains;
using Mellow.Compilers.Extensions;
using Mellow.Compilers.Matchers;
using Mellow.Compilers.Utility;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public abstract class MultipleParser : BaseParser
    {
        public abstract Type ItemType { get; }

        public abstract string? Literal { get; }
        public abstract Type? PatternType { get; }
        public abstract TypeSet Ignore { get; }
        /// <summary>
        /// <paramref name="paths"/> without duplicates by <paramref name="key"/>: of each set of duplicates, the one with
        /// the lowest <paramref name="cost"/> (the first, if they cost the same), in the first one's place.
        /// </summary>
        protected static List<T> KeepCheapest<T, TKey>(IEnumerable<T> paths, Func<T, TKey> key, Func<T, int> cost) where TKey : notnull
        {
            List<T> result = new List<T>();
            Dictionary<TKey, int> seen = new Dictionary<TKey, int>();
            foreach (T path in paths)
            {
                TKey pathKey = key(path);
                if (seen.TryGetValue(pathKey, out int index))
                {
                    if (cost(path) < cost(result[index])) result[index] = path;
                }
                else
                {
                    seen.Add(pathKey, result.Count);
                    result.Add(path);
                }
            }
            return result;
        }


        public static MultipleParser Create(
            string? literal, Type? patternType,
            Type itemType, TypeSet ignore)
        {
            Type type = typeof(MultipleParser<>).MakeGenericType(itemType);
            ConstructorInfo constructor = type.GetConstructor(new Type[] { typeof(string), typeof(Type), typeof(TypeSet) })!;
            return (MultipleParser)constructor.Invoke(new object?[] { literal, patternType, ignore});
        }

        public static MultipleParser Create(
            string? literal, Type? patternType, string? separatorLiteral,
            Type itemType, Type separatorType, TypeSet ignore)
        {
            Type type = typeof(MultipleParser<,>).MakeGenericType(itemType, separatorType);
            ConstructorInfo constructor = type.GetConstructor(new Type[] { typeof(string), typeof(Type), typeof(string), typeof(TypeSet) })!;
            return (MultipleParser)constructor.Invoke(new object?[] { literal, patternType, separatorLiteral, ignore });
        }
    }

    public class MultipleParser<Item> : MultipleParser
    {
        private PrefixedParser[]? parsers;

        public MultipleParser(string? literal, Type? patternType, TypeSet ignore)
        {
            Literal = literal;
            PatternType = patternType;
            Ignore = ignore;
        }

        public override Type ItemType => typeof(Item);

        public override string? Literal { get; }
        public override Type? PatternType { get; }
        public override TypeSet Ignore { get; }

        // The parser each path is waiting on, kept in step with the paths (which never include invalid ones once prepared).
        private BaseParser[] children = [];

        protected override BaseParser[] Children => children;

        private static BaseParser[] ChildrenOf(PrefixedParser[] parsers)
        {
            BaseParser[] result = new BaseParser[parsers.Length];
            for (int i = 0; i < parsers.Length; i++)
                result[i] = parsers[i].Parser;
            return result;
        }

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers == null)
            {
                parsers = GetInitialParsers(context).ToArray();
            }
            // While every path is still part-way through its item or separator, none ends or branches (see ConstructorParser).
            else if (parsers.Any(parser => parser.Status != ParserStatus.Valid))
            {
                parsers = GetParsers(parsers, context).ToArray();
            }
            else
            {
                context.Paths += parsers.Length;
                return;
            }

            children = ChildrenOf(parsers!);
            context.Paths += parsers!.Length;
        }

        private IEnumerable<PrefixedParser> GetInitialParsers(ParserContext context)
        {
            if (Ignore.Count > 0)
                yield return new IgnoreParser(this, EmptyChain<Item>.Instance, context);

            yield return new ItemParser(this, EmptyChain<Item>.Instance, context);
        }

        private IEnumerable<PrefixedParser> GetParsers(IEnumerable<PrefixedParser> parsers, ParserContext context)
            => KeepCheapest(parsers.SelectMany(parser => parser.GetNextGeneration(context)),
                // Paths that reach the same child parser in the same role have identical futures; keep the cheapest (see ConstructorParser).
                parser => (parser.GetType(), parser.Parser, parser.Guard), parser => parser.PrefixCost);

        protected override void Write(char character)
        {
            // Paths started this character after a conditional completion: drop them if the condition fails.
            bool died = false;
            foreach (PrefixedParser parser in parsers!)
            {
                if (parser.Guard is null) continue;
                if (parser.Guard.Matches(character)) parser.Dead = died = true;
                parser.Guard = null;
            }

            if (died)
            {
                parsers = parsers.Where(parser => !parser.Dead).ToArray();
                children = ChildrenOf(parsers);
            }
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser => parser.Status == ParserStatus.Complete))
                return ParserStatus.Complete;

            if (parsers!.Any(parser => parser.Status == ParserStatus.Valid))
                return ParserStatus.Valid;

            return ParserStatus.Invalid;
        }

        protected override object ReadValue()
        {
            PrefixedParser? completeParser = Chosen;

            if (completeParser is null) throw new Exception("Not complete");

            return new Multiple<Item>(completeParser.Read());
        }

        private PrefixedParser? Chosen =>
            parsers?.Where(parser => parser.Status == ParserStatus.Complete)
                .OrderBy(parser => parser.PathCost)
                .ThenBy(parser => parser.Parser.Lookahead is null ? 0 : 1)
                .FirstOrDefault();

        protected override Rule? DetermineLookahead() => Chosen?.Parser.Lookahead;

        protected override int DetermineCost() => Chosen?.PathCost ?? 0;

        private BaseParser CreateIgnoreParser(ParserContext context) => context.GetIgnoreParser(Ignore);
        private BaseParser CreateItemParser(ParserContext context) => context.GetParser(Literal, PatternType, null, ItemType, Ignore);

        private abstract class PrefixedParser
        {
            public PrefixedParser(MultipleParser<Item> parent, IChain<Item> prefix, BaseParser parser)
            {
                Parent = parent;
                Prefix = prefix;
                Parser = parser;
            }

            public MultipleParser<Item> Parent { get; }
            public IChain<Item> Prefix { get; }
            public BaseParser Parser { get; }

            /// <summary>Characters that mustn't come first on this path (it follows a keyword); checked on its first character.</summary>
            public Rule? Guard { get; set; }

            /// <summary>Whether the guard failed, ending this path.</summary>
            public bool Dead { get; set; }

            public ParserStatus Status => Dead ? ParserStatus.Invalid : Parser.Status;

            /// <summary>What the items before this one cost (see <see cref="NonterminalAttribute.Cost"/>).</summary>
            public int PrefixCost { get; set; }

            /// <summary>The cost including this item, once it's complete.</summary>
            public virtual int PathCost => PrefixCost;

            public abstract IChain<Item> Read();

            protected abstract IEnumerable<PrefixedParser> GetNext(ParserContext context);
            public IEnumerable<PrefixedParser> GetNextGeneration(ParserContext context)
            {
                switch (Status)
                {
                    case ParserStatus.Invalid:
                        return Enumerable.Empty<PrefixedParser>();
                    case ParserStatus.Complete:
                        // If the completion depends on the next character (a keyword), so do the paths that follow it.
                        Rule? guard = Parser.Lookahead;
                        int cost = PathCost;
                        PrefixedParser[] next = GetNext(context).ToArray();
                        foreach (PrefixedParser path in next)
                        {
                            path.Guard = guard;
                            path.PrefixCost = cost;
                        }
                        return next.Prepend(this);
                    default:
                        return this.Yield();
                }
            }
        }

        private class IgnoreParser : PrefixedParser
        {
            public IgnoreParser(MultipleParser<Item> parent, IChain<Item> prefix, ParserContext context)
                : base(parent, prefix, parent.CreateIgnoreParser(context)) { }

            public override IChain<Item> Read() => Prefix;
            
            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
            {
                yield return new ItemParser(Parent, Prefix, context);
            }
        }

        private class ItemParser : PrefixedParser
        {
            public ItemParser(MultipleParser<Item> parent, IChain<Item> prefix, ParserContext context) : base(parent, prefix, parent.CreateItemParser(context))
            {
            }

            public override IChain<Item> Read() => new PrefixChain<Item>(Prefix, (Item)Parser.Read());

            public override int PathCost => PrefixCost + Parser.Cost;

            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
            {
                IChain<Item> nextPrefix = Read();
                if (Parent.Ignore.Count > 0) yield return new IgnoreParser(Parent, nextPrefix, context);
                yield return new ItemParser(Parent, nextPrefix, context);
            }
        }

    }

    public class MultipleParser<Item, Separator> : MultipleParser
    {
        private PrefixedParser[]? parsers;

        public MultipleParser(string? literal, Type? patternType, string? separatorLiteral, TypeSet ignore)
        {
            Literal = literal;
            PatternType = patternType;
            SeparatorLiteral = separatorLiteral;
            Ignore = ignore;
        }

        public override Type ItemType => typeof(Item);
        public Type SeparatorType => typeof(Separator);
        public override string? Literal { get; }
        public override Type? PatternType { get; }
        public string? SeparatorLiteral { get; }
        public override TypeSet Ignore { get; }

        // The parser each path is waiting on, kept in step with the paths (which never include invalid ones once prepared).
        private BaseParser[] children = [];

        protected override BaseParser[] Children => children;

        private static BaseParser[] ChildrenOf(PrefixedParser[] parsers)
        {
            BaseParser[] result = new BaseParser[parsers.Length];
            for (int i = 0; i < parsers.Length; i++)
                result[i] = parsers[i].Parser;
            return result;
        }

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers == null)
            {
                parsers = GetInitialParsers(context).ToArray();
            }
            // While every path is still part-way through its item or separator, none ends or branches (see ConstructorParser).
            else if (parsers.Any(parser => parser.Status != ParserStatus.Valid))
            {
                parsers = GetParsers(parsers, context).ToArray();
            }
            else
            {
                context.Paths += parsers.Length;
                return;
            }

            children = ChildrenOf(parsers!);
            context.Paths += parsers!.Length;
        }

        private IEnumerable<PrefixedParser> GetInitialParsers(ParserContext context)
        {
            if (Ignore.Count > 0)
                yield return new BeforeItemParser(this, EmptyChain<Item>.Instance, EmptyChain<Separator>.Instance, context, true);

            yield return new ItemParser(this, EmptyChain<Item>.Instance, EmptyChain<Separator>.Instance, context);
        }

        private IEnumerable<PrefixedParser> GetParsers(IEnumerable<PrefixedParser> parsers, ParserContext context)
            => KeepCheapest(parsers.SelectMany(parser => parser.GetNextGeneration(context)),
                parser => (parser.GetType(), parser.Parser, parser.End, parser.Guard), parser => parser.PrefixCost);

        protected override void Write(char character)
        {
            // Paths started this character after a conditional completion: drop them if the condition fails.
            bool died = false;
            foreach (PrefixedParser parser in parsers!)
            {
                if (parser.Guard is null) continue;
                if (parser.Guard.Matches(character)) parser.Dead = died = true;
                parser.Guard = null;
            }

            if (died)
            {
                parsers = parsers.Where(parser => !parser.Dead).ToArray();
                children = ChildrenOf(parsers);
            }
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser => parser.EnumerableComplete))
                return ParserStatus.Complete;

            if (parsers!.Any(parser => parser.Status != ParserStatus.Invalid))
                return ParserStatus.Valid;

            return ParserStatus.Invalid;
        }

        protected override object ReadValue()
        {
            PrefixedParser? completeParser = Chosen;

            if (completeParser is null) throw new Exception("Not complete");

            return new Multiple<Item, Separator>(completeParser.ReadItems(), completeParser.ReadSeparators());
        }

        private PrefixedParser? Chosen =>
            parsers?.Where(parser => parser.EnumerableComplete)
                .OrderBy(parser => parser.PathCost)
                .ThenBy(parser => parser.Parser.Lookahead is null ? 0 : 1)
                .FirstOrDefault();

        protected override Rule? DetermineLookahead() => Chosen?.Parser.Lookahead;

        protected override int DetermineCost() => Chosen?.PathCost ?? 0;

        private BaseParser CreateIgnoreParser(ParserContext context) => context.GetIgnoreParser(Ignore);
        private BaseParser CreateSeparatorParser(ParserContext context) => context.GetParser(SeparatorLiteral, null, null, SeparatorType, Ignore);
        private BaseParser CreateItemParser(ParserContext context) => context.GetParser(Literal, PatternType, null, ItemType, Ignore);

        private abstract class PrefixedParser
        {
            public PrefixedParser(MultipleParser<Item, Separator> parent, IChain<Item> prefixItems, IChain<Separator> prefixSeparators, BaseParser parser, bool end)
            {
                Parent = parent;
                PrefixItems = prefixItems;
                PrefixSeparators = prefixSeparators;
                Parser = parser;
                End = end;
            }

            public MultipleParser<Item, Separator> Parent { get; }
            public IChain<Item> PrefixItems { get; }
            public IChain<Separator> PrefixSeparators { get; }
            public BaseParser Parser { get; }
            public bool End { get; }

            /// <summary>Characters that mustn't come first on this path (it follows a keyword); checked on its first character.</summary>
            public Rule? Guard { get; set; }

            /// <summary>Whether the guard failed, ending this path.</summary>
            public bool Dead { get; set; }

            public ParserStatus Status => Dead ? ParserStatus.Invalid : Parser.Status;

            public bool EnumerableComplete => End && Status == ParserStatus.Complete;

            /// <summary>What the items and separators before this one cost (see <see cref="NonterminalAttribute.Cost"/>).</summary>
            public int PrefixCost { get; set; }

            /// <summary>The cost including this item or separator, once it's complete.</summary>
            public virtual int PathCost => PrefixCost;

            public abstract IChain<Item> ReadItems();
            public abstract IChain<Separator> ReadSeparators();

            protected abstract IEnumerable<PrefixedParser> GetNext(ParserContext context);
            public IEnumerable<PrefixedParser> GetNextGeneration(ParserContext context)
            {
                switch (Status)
                {
                    case ParserStatus.Invalid:
                        return Enumerable.Empty<PrefixedParser>();
                    case ParserStatus.Complete:
                        // If the completion depends on the next character (a keyword), so do the paths that follow it.
                        Rule? guard = Parser.Lookahead;
                        int cost = PathCost;
                        PrefixedParser[] next = GetNext(context).ToArray();
                        foreach (PrefixedParser path in next)
                        {
                            path.Guard = guard;
                            path.PrefixCost = cost;
                        }
                        return next.Prepend(this);
                    default:
                        return this.Yield();
                }
            }
        }

        private abstract class IgnoreParser : PrefixedParser
        {
            public IgnoreParser(MultipleParser<Item, Separator> parent, IChain<Item> prefixItems, IChain<Separator> prefixSeparators, ParserContext context, bool end)
                : base(parent, prefixItems, prefixSeparators, parent.CreateIgnoreParser(context), end) { }

            public override IChain<Item> ReadItems() => PrefixItems;
            public override IChain<Separator> ReadSeparators() => PrefixSeparators;
        }

        private class BeforeItemParser : IgnoreParser
        {
            public BeforeItemParser(MultipleParser<Item, Separator> parent, IChain<Item> prefixItems, IChain<Separator> prefixSeparators, ParserContext context, bool end)
                : base(parent, prefixItems, prefixSeparators, context, end)
            {
            }

            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
            {
                yield return new ItemParser(Parent, ReadItems(), ReadSeparators(), context);
            }
        }

        private class BeforeSeparatorParser : IgnoreParser
        {
            public BeforeSeparatorParser(MultipleParser<Item, Separator> parent, IChain<Item> prefixItems, IChain<Separator> prefixSeparators, ParserContext context)
                : base(parent, prefixItems, prefixSeparators, context, true)
            {
            }

            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
            {
                yield return new SeparatorParser(Parent, ReadItems(), ReadSeparators(), context);
            }
        }

        private class SeparatorParser : PrefixedParser
        {
            public SeparatorParser(MultipleParser<Item, Separator> parent, IChain<Item> prefixItems, IChain<Separator> prefixSeparators, ParserContext context)
                : base(parent, prefixItems, prefixSeparators, parent.CreateSeparatorParser(context), false)
            {
            }

            public override IChain<Item> ReadItems() => PrefixItems;
            public override IChain<Separator> ReadSeparators() => new PrefixChain<Separator>(PrefixSeparators, (Separator)Parser.Read());

            public override int PathCost => PrefixCost + Parser.Cost;

            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
            {
                if (Parent.Ignore.Count > 0) yield return new BeforeItemParser(Parent, ReadItems(), ReadSeparators(), context, false);
                yield return new ItemParser(Parent, ReadItems(), ReadSeparators(), context);
            }
        }

        private class ItemParser : PrefixedParser
        {
            public ItemParser(MultipleParser<Item, Separator> parent, IChain<Item> prefixItems, IChain<Separator> prefixSeparators, ParserContext context)
                : base(parent, prefixItems, prefixSeparators, parent.CreateItemParser(context), true)
            {
            }

            public override IChain<Item> ReadItems() => new PrefixChain<Item>(PrefixItems, (Item)Parser.Read());
            public override IChain<Separator> ReadSeparators() => PrefixSeparators;

            public override int PathCost => PrefixCost + Parser.Cost;

            protected override IEnumerable<PrefixedParser> GetNext(ParserContext context)
            {
                if (Parent.Ignore.Count > 0) yield return new BeforeSeparatorParser(Parent, ReadItems(), ReadSeparators(), context);
                yield return new SeparatorParser(Parent, ReadItems(), ReadSeparators(), context);
            }
        }

    }
}

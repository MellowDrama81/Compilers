using Mellow.Compilers.Rules;
using System.Collections.Concurrent;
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
        private readonly TypeSet ignore;
        private readonly Info info;

        /// <summary>What every ConstructorParser for one constructor shares: reflection results, and which characters each part can start with.</summary>
        private sealed class Info
        {
            public Info(TypeSet ignore, ParameterInfo[] parameters, int cost)
            {
                Ignore = ignore;
                Parameters = parameters;
                Cost = cost;
                SameLine = parameters.Select((parameter, index) => index > 0 && parameter.GetCustomAttribute<SameLineAttribute>() is not null).ToArray();
                IgnoreStarts = FirstCharacters.ForIgnore(ignore);
                ParameterStarts = parameters.Select(parameter => FirstCharacters.ForParameter(parameter, ignore)).ToArray();
            }

            public TypeSet Ignore { get; }
            public ParameterInfo[] Parameters { get; }
            public FirstCharacters.Table<bool> IgnoreStarts { get; }
            public FirstCharacters.Table<bool>[] ParameterStarts { get; }

            /// <summary>The rule's own cost (see <see cref="NonterminalAttribute.Cost"/>).</summary>
            public int Cost { get; }

            /// <summary>For each parameter, whether it must start on the line the one before it ended on (see <see cref="SameLineAttribute"/>).</summary>
            public bool[] SameLine { get; }
        }

        private static readonly ConcurrentDictionary<(Type, ConstructorInfo), Info> constructorInfo = new();

        public ConstructorParser(Type type, ConstructorInfo constructor)
        {
            info = GetInfo(type, constructor);
            ignore = info.Ignore;
            parameters = info.Parameters;

            Type = type;
            Constructor = constructor;
            parsers = null;
        }

        private static Info GetInfo(Type type, ConstructorInfo constructor) =>
            constructorInfo.GetOrAdd((type, constructor), key => new Info(
                ComputeIgnore(key.Item1, key.Item2), key.Item2.GetParameters(), key.Item2.GetCustomAttribute<NonterminalAttribute>()?.Cost ?? 0));

        /// <summary>The patterns a rule skips between its parameters (and before the first), from <see cref="IgnoreAttribute"/> and <see cref="IIgnore{T}"/>.</summary>
        internal static TypeSet GetIgnore(Type type, ConstructorInfo constructor) => GetInfo(type, constructor).Ignore;

        private static TypeSet ComputeIgnore(Type type, ConstructorInfo constructor)
        {
            Type[] interfaces = type.GetInterfaces();

            IEnumerable<Type> ignoreFromAttributes =
                interfaces.SelectMany(iface => iface.GetCustomAttributes<IgnoreAttribute>())
                    .Concat(type.GetCustomAttributes<IgnoreAttribute>())
                    .Concat(constructor.GetCustomAttributes<IgnoreAttribute>())
                    .SelectMany(attribute => attribute.PatternTypes);

            IEnumerable<Type> ignoreFromInterfaces = interfaces
                .Where(iface => iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IIgnore<>))
                .Select(iface => iface.GetGenericArguments()[0]);

            return new TypeSet(ignoreFromAttributes.Concat(ignoreFromInterfaces));
        }

        public Type Type { get; }
        public ConstructorInfo Constructor { get; }

        // The parser each path is waiting on, kept in step with the paths.
        private BaseParser[] children = [];

        protected override BaseParser[] Children => children;

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers == null)
            {
                parsers = GetInitialParsers(context);
                children = ChildrenOf(parsers);
            }
            // While every path is still part-way through its parameter, none ends or branches, so the paths (already
            // distinct) stay as they are. That's most paths for most characters, so it's worth not rebuilding them.
            else if (!AllValid(parsers))
            {
                parsers = GetParsers(parsers, context);
                children = ChildrenOf(parsers);
            }

            context.Paths += parsers!.Length;
        }

        private static bool AllValid(IndexedParser[] parsers)
        {
            foreach (IndexedParser parser in parsers)
                if (parser.Status != ParserStatus.Valid) return false;
            return true;
        }

        private static BaseParser[] ChildrenOf(IndexedParser[] parsers)
        {
            BaseParser[] result = new BaseParser[parsers.Length];
            for (int i = 0; i < parsers.Length; i++)
                result[i] = parsers[i].Parser;
            return result;
        }

        // Only paths that can take this, the rule's first character (see FirstCharacters).
        private IndexedParser[] GetInitialParsers(ParserContext context)
        {
            bool startsWithIgnore = ignore.Count > 0 && info.IgnoreStarts.Get(context.Character);
            bool startsWithParameter = info.ParameterStarts[0].Get(context.Character);

            IndexedParser[] result = new IndexedParser[(startsWithIgnore ? 1 : 0) + (startsWithParameter ? 1 : 0)];
            int index = 0;
            if (startsWithIgnore)
                result[index++] = new IndexedParser(EmptyChain<object>.Instance, 0, context.GetIgnoreParser(ignore), true);
            if (startsWithParameter)
                result[index++] = new IndexedParser(EmptyChain<object>.Instance, 0, context.GetParser(parameters[0], ignore), false);
            return result;
        }

        /// <summary>
        /// The paths for the next character: the live ones, plus the continuations of those that completed.
        /// </summary>
        /// <remarks>
        /// Paths that reach the same child parser (cached per type and position) at the same parameter have identical
        /// futures, e.g. when whitespace could belong to this rule or to its parent. Only the first is kept; otherwise
        /// the number of paths grows exponentially with the input. A path with a condition (Guard) isn't
        /// interchangeable with one without, so the guard is part of what has to match.
        /// </remarks>
        private IndexedParser[] GetParsers(IndexedParser[] parsers, ParserContext context)
        {
            Paths next = new Paths(parsers.Length + 2);

            foreach (IndexedParser parser in parsers)
            {
                if (parser.Status == ParserStatus.Invalid) continue;

                next.Add(parser);

                if (parser.Status != ParserStatus.Complete) continue;

                int nextIndex = parser.NextIndex;
                // If the completion depends on the next character (a keyword), so do the paths that follow it.
                Rule? guard = parser.Parser.Lookahead;

                // Only continuations that can take this character: the rest would die on it (see FirstCharacters).
                bool continuesWithIgnore = !parser.Ignore && ignore.Count > 0 && info.IgnoreStarts.Get(context.Character);
                bool continuesWithParameter = nextIndex < parameters.Length && info.ParameterStarts[nextIndex].Get(context.Character);
                if (!continuesWithIgnore && !continuesWithParameter) continue;

                // Both continuations carry the same values so far, so they're read once, as is their cost.
                IChain<object> values = parser.ReadAll();
                int cost = parser.PathCost;

                if (continuesWithIgnore)
                    next.Add(new IndexedParser(values, nextIndex, context.GetIgnoreParser(ignore), true) { Guard = guard, PrefixCost = cost });

                if (continuesWithParameter)
                    next.Add(new IndexedParser(values, nextIndex, context.GetParser(parameters[nextIndex], ignore), false)
                        { Guard = guard, PrefixCost = cost, PendingSameLine = info.SameLine[nextIndex] });
            }

            return next.ToArray();
        }

        /// <summary>
        /// Paths without duplicates (see <see cref="GetParsers"/>). Of two that are the same, the one that has cost less
        /// so far is kept (the first, if they cost the same), in the first one's place. There are usually only a few, so
        /// a duplicate is looked for one by one; past a handful, a dictionary takes over.
        /// </summary>
        private struct Paths
        {
            private const int Few = 8;
            private readonly List<IndexedParser> list;
            private Dictionary<(BaseParser, int, bool, Rule?), int>? keys;

            public Paths(int capacity) => list = new List<IndexedParser>(capacity);

            public void Add(IndexedParser path)
            {
                if (keys is not null)
                {
                    if (keys.TryGetValue(Key(path), out int index)) Keep(index, path);
                    else
                    {
                        keys.Add(Key(path), list.Count);
                        list.Add(path);
                    }
                    return;
                }

                for (int i = 0; i < list.Count; i++)
                {
                    IndexedParser existing = list[i];
                    if (existing.Parser == path.Parser && existing.Index == path.Index && existing.Ignore == path.Ignore && Equals(existing.Guard, path.Guard))
                    {
                        Keep(i, path);
                        return;
                    }
                }

                list.Add(path);
                if (list.Count > Few)
                {
                    keys = new Dictionary<(BaseParser, int, bool, Rule?), int>();
                    for (int i = 0; i < list.Count; i++) keys.TryAdd(Key(list[i]), i);
                }
            }

            private void Keep(int index, IndexedParser path)
            {
                if (path.PrefixCost < list[index].PrefixCost) list[index] = path;
            }

            private static (BaseParser, int, bool, Rule?) Key(IndexedParser path) => (path.Parser, path.Index, path.Ignore, path.Guard);

            public IndexedParser[] ToArray() => list.ToArray();
        }
        private int line, previousLine;

        protected override void Locate(ParserContext context)
        {
            line = context.Line;
            previousLine = context.PreviousLine;
        }

        protected override void Write(char character)
        {
            // Paths started this character after a conditional completion: drop them if the condition fails.
            bool died = false;
            foreach (IndexedParser parser in parsers!)
            {
                // A parameter that must be on the same line as the one before it: checked at its first character that
                // isn't whitespace, so its own leading whitespace, or the previous parameter's trailing whitespace,
                // can't hide a line break.
                if (parser.PendingSameLine && !char.IsWhiteSpace(character))
                {
                    if (line != previousLine) parser.Dead = died = true;
                    parser.PendingSameLine = false;
                }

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
            ParserStatus best = ParserStatus.Invalid;
            foreach (IndexedParser parser in parsers!)
            {
                ParserStatus status = parser.Status;
                if (status == ParserStatus.Complete && parser.NextIndex == parameters.Length) return ParserStatus.Complete;
                if (status != ParserStatus.Invalid) best = ParserStatus.Valid;
            }
            return best;
        }

        protected override object ReadValue()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            IndexedParser? completeParser = Chosen;

            if (completeParser is null) throw new Exception("Not complete");

            object[] parameterValues = completeParser.ReadAll().ToArray();

            return Constructor.Invoke(parameterValues);
        }
                
        /// <summary>
        /// The complete path to read: the one that costs least, then one with no condition on what follows (see
        /// <see cref="BaseParser.ChooseComplete"/>).
        /// </summary>
        private IndexedParser? Chosen
        {
            get
            {
                if (parsers is null) return null;

                // Usually only one path is complete, and then there's nothing to weigh.
                IndexedParser? only = null;
                int complete = 0;
                foreach (IndexedParser parser in parsers)
                {
                    if (parser.Status != ParserStatus.Complete || parser.NextIndex != parameters.Length) continue;
                    only = parser;
                    if (++complete > 1) break;
                }
                if (complete <= 1) return only;

                IndexedParser? best = null;
                int bestCost = 0;
                foreach (IndexedParser parser in parsers)
                {
                    if (parser.Status != ParserStatus.Complete || parser.NextIndex != parameters.Length) continue;
                    int cost = parser.PathCost;
                    if (best is null || cost < bestCost || cost == bestCost && best.Parser.Lookahead is not null && parser.Parser.Lookahead is null)
                    {
                        best = parser;
                        bestCost = cost;
                    }
                }
                return best;
            }
        }

        protected override Rule? DetermineLookahead() => Chosen?.Parser.Lookahead;

        protected override int DetermineCost() => info.Cost + (Chosen?.PathCost ?? 0);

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

            /// <summary>Characters that mustn't come first on this path (it follows a keyword); checked on its first character.</summary>
            public Rule? Guard { get; set; }

            /// <summary>Whether the guard failed, ending this path.</summary>
            public bool Dead { get; set; }

            /// <summary>What the parameters before this one cost (see <see cref="NonterminalAttribute.Cost"/>).</summary>
            public int PrefixCost { get; init; }

            /// <summary>The cost including this parameter, once it's complete.</summary>
            public int PathCost => Ignore ? PrefixCost : PrefixCost + Parser.Cost;

            /// <summary>Whether this parameter must still be checked to start on the line the previous one ended on.</summary>
            public bool PendingSameLine { get; set; }

            public ParserStatus Status => Dead ? ParserStatus.Invalid : Parser.Status;
            public IChain<object> ReadAll() => Ignore ? Prefix : new PrefixChain<object>(Prefix, Parser.Read());
        }

        public override string ToString() => $"{Constructor.DeclaringType?.Name}({String.Join(",", parameters.Select(p => p.ParameterType.Name))})";
    }
}

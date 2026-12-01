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
        private TypeSet ignore;

        // Reflection results per constructor, shared by every ConstructorParser created for it.
        private static readonly ConcurrentDictionary<(Type, ConstructorInfo), (TypeSet Ignore, ParameterInfo[] Parameters)> constructorInfo = new();

        public ConstructorParser(Type type, ConstructorInfo constructor)
        {
            (ignore, parameters) = constructorInfo.GetOrAdd((type, constructor), key => (GetIgnore(key.Item1, key.Item2), key.Item2.GetParameters()));

            Type = type;
            Constructor = constructor;
            parsers = null;
        }

        private static TypeSet GetIgnore(Type type, ConstructorInfo constructor)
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

        protected override IEnumerable<BaseParser> Children => parsers!.Where(parser => !parser.Dead).Select(parser => parser.Parser);

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers == null)
            {
                parsers = GetInitialParsers(context).ToArray();
            }
            // While every path is still part-way through its parameter, none ends or branches, so the paths (already
            // distinct) stay as they are. That's most paths for most characters, so it's worth not rebuilding them.
            else if (parsers.Any(parser => parser.Status != ParserStatus.Valid))
            {
                // Paths that reach the same child parser (cached per type and position) at the same parameter have
                // identical futures, e.g. when whitespace could belong to this rule or to its parent. Keep only the
                // first; otherwise the number of paths grows exponentially with the input.
                // A path with a condition (Guard) isn't interchangeable with one without, so the guard is part of the key.
                parsers = GetParsers(parsers, context)
                    .DistinctBy(parser => (parser.Parser, parser.Index, parser.Ignore, parser.Guard))
                    .ToArray();
            }

            context.Paths += parsers!.Length;
        }

        private IEnumerable<IndexedParser> GetInitialParsers(ParserContext context)
        {
            if (ignore.Count > 0)
                yield return new IndexedParser(EmptyChain<object>.Instance, 0, context.GetIgnoreParser(ignore), true);

            yield return new IndexedParser(EmptyChain<object>.Instance, 0, context.GetParser(parameters[0], ignore), false);
        }

        private IEnumerable<IndexedParser> GetParsers(IEnumerable<IndexedParser> parsers, ParserContext context)
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): GetParsers");

            foreach (IndexedParser parser in parsers)
            {
                if (parser.Status != ParserStatus.Invalid)
                {
                    yield return parser;

                    if (parser.Status == ParserStatus.Complete)
                    {
                        int nextIndex = parser.NextIndex;
                        // If the completion depends on the next character (a keyword), so do the paths that follow it.
                        Rule? guard = parser.Parser.Lookahead;

                        bool continuesWithIgnore = !parser.Ignore && ignore.Count > 0;
                        bool continuesWithParameter = nextIndex < parameters.Length;
                        if (!continuesWithIgnore && !continuesWithParameter) continue;

                        // Both continuations carry the same values so far, so they're read once.
                        IChain<object> values = parser.ReadAll();

                        if (continuesWithIgnore)
                            yield return new IndexedParser(values, nextIndex, context.GetIgnoreParser(ignore), true) { Guard = guard };

                        if (continuesWithParameter)
                            yield return new IndexedParser(values, nextIndex, context.GetParser(parameters[nextIndex],ignore), false) { Guard = guard };
                    }
                }
            }

            //Console.WriteLine($"{INDENT}{this} ({ID}): /GetParsers");
        }
                
        protected override void Write(char character)
        {
            // Paths started this character after a conditional completion: drop them if the condition fails.
            foreach (IndexedParser parser in parsers!)
            {
                if (parser.Guard is null) continue;
                if (parser.Guard.Matches(character)) parser.Dead = true;
                parser.Guard = null;
            }
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser => parser.Status == ParserStatus.Complete && parser.NextIndex == parameters.Length))
                return ParserStatus.Complete;
            if (parsers!.Any(parser => parser.Status != ParserStatus.Invalid))
                return ParserStatus.Valid;
            return ParserStatus.Invalid;
        }

        protected override object ReadValue()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            IndexedParser? completeParser = Chosen;

            if (completeParser is null) throw new Exception("Not complete");

            object[] parameterValues = completeParser.ReadAll().ToArray();

            return Constructor.Invoke(parameterValues);
        }
                
        /// <summary>The complete path to read, preferring one with no condition on what follows (see <see cref="ClassParser"/>).</summary>
        private IndexedParser? Chosen
        {
            get
            {
                if (parsers is null) return null;

                IndexedParser? conditional = null;
                foreach (IndexedParser parser in parsers)
                {
                    if (parser.Status != ParserStatus.Complete || parser.NextIndex != parameters.Length) continue;
                    if (parser.Parser.Lookahead is null) return parser;
                    conditional ??= parser;
                }
                return conditional;
            }
        }

        protected override Rule? DetermineLookahead() => Chosen?.Parser.Lookahead;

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

            public ParserStatus Status => Dead ? ParserStatus.Invalid : Parser.Status;
            public IChain<object> ReadAll() => Ignore ? Prefix : new PrefixChain<object>(Prefix, Parser.Read());
        }

        public override string ToString() => $"{Constructor.DeclaringType?.Name}({String.Join(",", parameters.Select(p => p.ParameterType.Name))})";
    }
}

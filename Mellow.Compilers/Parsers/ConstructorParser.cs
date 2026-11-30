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

        protected override IEnumerable<BaseParser> Children => parsers!.Select(parser => parser.Parser);

        protected override void PrepareChildren(ref ParserContext context)
        {
            if (parsers == null)
            {
                parsers = GetInitialParsers(context).ToArray();
            }
            else
            {
                // Paths that reach the same child parser (cached per type and position) at the same parameter have
                // identical futures, e.g. when whitespace could belong to this rule or to its parent. Keep only the
                // first; otherwise the number of paths grows exponentially with the input.
                parsers = GetParsers(parsers, context)
                    .DistinctBy(parser => (parser.Parser, parser.Index, parser.Ignore))
                    .ToArray();
            }
        }

        private IEnumerable<IndexedParser> GetInitialParsers(ParserContext context)
        {
            if (ignore.Count() > 0)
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

                        if (!parser.Ignore && ignore.Count() > 0)
                            yield return new IndexedParser(parser.ReadAll(), nextIndex, context.GetIgnoreParser(ignore), true);

                        if (nextIndex < parameters.Length)
                            yield return new IndexedParser(parser.ReadAll(), nextIndex, context.GetParser(parameters[nextIndex],ignore), false);
                    }
                }
            }

            //Console.WriteLine($"{INDENT}{this} ({ID}): /GetParsers");
        }
                
        protected override void Write(char character)
        {
        }

        protected override ParserStatus DetermineStatus()
        {
            if (parsers!.Any(parser => parser.Status == ParserStatus.Complete && parser.NextIndex == parameters.Length))
                return ParserStatus.Complete;
            if (parsers!.Any(parser => parser.Status != ParserStatus.Invalid))
                return ParserStatus.Valid;
            return ParserStatus.Invalid;
        }

        public override object Read()
        {
            //Console.WriteLine($"{INDENT}{this} ({ID}): READ");

            IndexedParser? completeParser = parsers?
                .FirstOrDefault(matcher => matcher.Status == ParserStatus.Complete && matcher.NextIndex == parameters.Length);

            if (completeParser is null) throw new Exception("Not complete");

            object[] parameterValues = completeParser.ReadAll().ToArray();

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

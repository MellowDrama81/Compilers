using Mellow.Compilers.Chains;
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
        private IIndexedMatcher[] parsers;

        private bool valid;
        private bool complete;

        public ConstructorParser(ConstructorInfo constructor)
        {
            Constructor = constructor;
            parameters = constructor.GetParameters();
            parsers = new IIndexedMatcher[] { new StartIndexedMatcher() };
            valid = true;
            complete = parameters.Length == 0;
        }

        public ConstructorInfo Constructor { get; }

        public override bool Valid => valid;

        public override bool Complete => complete;

        protected override void Update(ParserGeneration generation, SourceCharacter character)
        {
            parsers = GetParsers(generation).ToArray();

            foreach (IIndexedMatcher matcher in parsers)
                matcher.Write(generation, character);

            valid = parsers.Any(matcher => matcher.Valid);
            complete = parsers.Any(matcher => matcher.Complete && matcher.Index == parameters.Length - 1);
        }

        private IEnumerable<IIndexedMatcher> GetParsers(ParserGeneration generation)
        {
            foreach (IIndexedMatcher parser in parsers)
            {
                if (parser.Valid)
                {
                    yield return parser;

                    int nextIndex = parser.Index + 1;
                    if (parser.Complete && nextIndex < parameters.Length)
                        yield return new IndexedMatcher(parser.ReadAll(), nextIndex, GetParser(generation, parameters[nextIndex]));
                }
            }
        }

        private static BaseParser GetParser(ParserGeneration generation, ParameterInfo parameter) => generation.GetParser(parameter);
        
        public override object Read()
        {
            IIndexedMatcher? completeMatcher = parsers.FirstOrDefault(matcher => matcher.Complete && matcher.Index == parameters.Length - 1);

            if (completeMatcher is null) throw new Exception("Not complete");

            object[] parameterValues = completeMatcher.ReadAll().ToArray();

            return Constructor.Invoke(parameterValues);
        }

        private interface IIndexedMatcher
        {
            int Index { get; }
            bool Valid { get; }
            bool Complete { get; }
            void Write(ParserGeneration generation, SourceCharacter character);
            public IChain<object> ReadAll();
        }

        private class IndexedMatcher : IIndexedMatcher
        {
            public IndexedMatcher(IChain<object> prefix, int index, BaseParser matcher)
            {
                Prefix = prefix;
                Index = index;
                Matcher = matcher;
            }

            public IChain<object> Prefix { get; }
            public int Index { get; }
            public BaseParser Matcher { get; }

            public bool Valid => Matcher.Valid;

            public bool Complete => Matcher.Complete;

            public void Write(ParserGeneration generation, SourceCharacter character)
            {
                Matcher.Write(generation, character);
            }

            public IChain<object> ReadAll() => new PrefixChain<object>(Prefix, Matcher.Read());
        }

        private class StartIndexedMatcher : IIndexedMatcher
        {
            private bool empty;

            public StartIndexedMatcher()
            {
                empty = true;
            }

            public int Index => -1;

            public bool Valid => empty;

            public bool Complete => empty;

            public IChain<object> ReadAll() => EmptyChain<object>.Instance;

            public void Write(ParserGeneration generation, SourceCharacter character)
            {
                empty = false;
            }
        }

    }
}

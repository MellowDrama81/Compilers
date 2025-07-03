using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Mellow.Compilers
{
    public class ConstructorMatcher : IMatcher
    {
        private readonly ParameterInfo[] parameters;
        private IIndexedMatcher[] matchers;

        public ConstructorMatcher(ConstructorInfo constructor)
        {
            Constructor = constructor;
            parameters = constructor.GetParameters();
            matchers = new IIndexedMatcher[] { new StartIndexedMatcher() };
            Valid = true;
            Complete = parameters.Length == 0;
        }

        public ConstructorInfo Constructor { get; }

        public bool Valid { get; private set; }

        public bool Complete { get; private set; }

        public void Write(MatcherGeneration generation, Token token)
        {
            matchers = GetMatchers(generation).ToArray();

            foreach (IIndexedMatcher matcher in matchers)
                matcher.Write(generation, token);

            Valid = matchers.Any(matcher => matcher.Valid);
            Complete = matchers.Any(matcher => matcher.Complete && matcher.Index == parameters.Length - 1);
        }

        private IEnumerable<IIndexedMatcher> GetMatchers(MatcherGeneration generation)
        {
            foreach(IIndexedMatcher matcher in matchers)
            {
                if (matcher.Valid)
                {
                    yield return matcher;

                    int nextIndex = matcher.Index + 1;
                    if (matcher.Complete && nextIndex < parameters.Length)
                        yield return new IndexedMatcher(matcher.ReadAll(), nextIndex, GetMatcher(generation, parameters[nextIndex]));
                }
            }
        }

        private static IMatcher GetMatcher(MatcherGeneration generation, ParameterInfo parameter)
        {
            Console.WriteLine($"GetMatcher(generation, {parameter})");

            TerminalAttribute[] terminalAttributes = parameter.GetCustomAttributes<TerminalAttribute>().ToArray();

            if (terminalAttributes.Length == 0)
                return generation.GetMatcher(parameter.ParameterType);

            return new TerminalSetMatcher(terminalAttributes.SelectMany(terminalAttribute => terminalAttribute.Terminals));
        }

        public object Read()
        {
            IIndexedMatcher? completeMatcher = matchers.FirstOrDefault(matcher => matcher.Complete && matcher.Index == parameters.Length - 1);

            if (completeMatcher is null) throw new Exception("Not complete");

            object[] parameterValues = completeMatcher.ReadAll().Parameters.ToArray();

            return Constructor.Invoke(parameterValues);
        }

        private interface IIndexedMatcher
        {
            int Index { get; }
            bool Valid { get; }
            bool Complete { get; }
            void Write(MatcherGeneration generation, Token token);
            public IParameterChain ReadAll();
        }

        private class IndexedMatcher : IIndexedMatcher
        {
            public IndexedMatcher(IParameterChain prefix, int index, IMatcher matcher)
            {
                Prefix = prefix;
                Index = index;
                Matcher = matcher;
            }

            public IParameterChain Prefix { get; }
            public int Index { get; }
            public IMatcher Matcher { get; }

            public bool Valid => Matcher.Valid;

            public bool Complete => Matcher.Complete;

            public void Write(MatcherGeneration generation, Token token)
            {
                Matcher.Write(generation, token);
            }

            public IParameterChain ReadAll() => new ParameterChain(Prefix, Matcher.Read());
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

            public IParameterChain ReadAll() => EmptyParameterChain.Instance;

            public void Write(MatcherGeneration generation, Token token)
            {
                empty = false;
            }
        }

        private interface IParameterChain
        {
            public IEnumerable<object> Parameters { get; }
        }

        private class ParameterChain : IParameterChain
        {
            public ParameterChain(IParameterChain previous, object value)
            {
                Previous = previous;
                Value = value;
            }

            public IParameterChain Previous { get; }
            public object Value { get; }

            public IEnumerable<object> Parameters => Previous.Parameters.Append(Value);
        }

        private class EmptyParameterChain : IParameterChain
        {
            private EmptyParameterChain() { }
            public IEnumerable<object> Parameters => Enumerable.Empty<object>();

            public static EmptyParameterChain Instance { get; } = new EmptyParameterChain();
        }
    }
}

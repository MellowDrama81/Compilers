using Mellow.Compilers.Matchers;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Mellow.Compilers.Parsers
{
    /// <summary>
    /// Whether a rule can start with a given character, so that parsers that would die on their first character are
    /// never created. That's most of the parsers created: after an operand, for instance, a path starts for every
    /// operator that could follow it, and all but one fail at once.
    /// </summary>
    /// <remarks>
    /// The first character always goes to a rule's first parameter, or to what its constructor ignores (whitespace,
    /// say), since nothing matches an empty string. So a rule can start with a character if some chain of first
    /// parameters (through interfaces and lists) leads to a token that accepts it. That's reachability in a graph that
    /// has cycles wherever rules are left-recursive, so it's a depth-first search with a visited set. A search answers
    /// its root exactly, but a "no" for a node part-way down it can be wrong (it may have relied on a node still being
    /// searched), so only "yes" answers and the root's answer are remembered.
    /// </remarks>
    internal static class FirstCharacters
    {
        private static readonly ConcurrentDictionary<(Type, char), bool> types = new();
        private static readonly ConcurrentDictionary<(Type, char), bool> classes = new();
        private static readonly ConcurrentDictionary<(ParameterInfo, char), bool> parameters = new();
        private static readonly ConcurrentDictionary<(TypeSet, char), bool> ignores = new();
        private static readonly ConcurrentDictionary<(object, char), bool> tokens = new();
        private static readonly ConcurrentDictionary<object, IMatcher> matchers = new();

        /// <summary>Whether any implementation of <paramref name="type"/> (or the class itself) can start with <paramref name="character"/>.</summary>
        public static bool TypeCanStart(Type type, char character)
        {
            if (types.TryGetValue((type, character), out bool known)) return known;

            bool result = new Search(character).Type(type);
            types[(type, character)] = result;
            return result;
        }

        /// <summary>Whether the class <paramref name="type"/> itself (through its own constructors) can start with <paramref name="character"/>.</summary>
        public static bool ClassCanStart(Type type, char character) =>
            classes.GetOrAdd((type, character), key => new Search(key.Item2).Class(key.Item1));

        /// <summary>Whether <paramref name="parameter"/>, in a rule that ignores <paramref name="ignore"/>, can start with <paramref name="character"/>.</summary>
        public static bool ParameterCanStart(ParameterInfo parameter, TypeSet ignore, char character)
        {
            if (parameters.TryGetValue((parameter, character), out bool known)) return known;

            bool result = new Search(character).Parameter(parameter, ignore);
            parameters[(parameter, character)] = result;
            return result;
        }

        private static readonly ConcurrentDictionary<Type, Table<Type[]>> implementations = new();

        // Bumped by Reset, so that tables held elsewhere (by ConstructorParser) know to forget their answers.
        private static int generation;

        /// <summary>Forgets every answer, for when an assembly loads and may add implementations.</summary>
        public static void Reset()
        {
            Interlocked.Increment(ref generation);
            types.Clear();
            classes.Clear();
            parameters.Clear();
            ignores.Clear();
            implementations.Clear();
        }

        /// <summary>The nonterminal implementations of <paramref name="type"/> that can start with <paramref name="character"/>, in their usual order.</summary>
        public static Type[] Implementations(Type type, char character) =>
            implementations.GetOrAdd(type, type => new Table<Type[]>(character =>
                ParserHelpers.GetNonterminalImplementations(type).Where(implementation => ClassCanStart(implementation, character)).ToArray()))
            .Get(character);

        /// <summary>A table of whether <paramref name="parameter"/> can start with each character (see <see cref="ParameterCanStart"/>).</summary>
        public static Table<bool> ForParameter(ParameterInfo parameter, TypeSet ignore) =>
            new Table<bool>(character => ParameterCanStart(parameter, ignore, character));

        /// <summary>A table of whether something <paramref name="ignore"/>d can start with each character.</summary>
        public static Table<bool> ForIgnore(TypeSet ignore) =>
            new Table<bool>(character => IgnoreCanStart(ignore, character));

        /// <summary>
        /// Answers per character, worked out once each. Parsers ask at every character, so ASCII answers are in an
        /// array rather than a dictionary. Two threads may both work out the same answer, which is harmless.
        /// </summary>
        public sealed class Table<T>
        {
            private readonly Func<char, T> compute;
            private readonly T[] ascii = new T[128];
            private readonly bool[] known = new bool[128];
            private readonly ConcurrentDictionary<char, T> other = new();

            private int tableGeneration = Volatile.Read(ref generation);

            public Table(Func<char, T> compute) => this.compute = compute;

            public T Get(char character)
            {
                int current = Volatile.Read(ref generation);
                if (current != tableGeneration)
                {
                    Array.Clear(known);
                    other.Clear();
                    tableGeneration = current;
                }

                if (character >= 128) return other.GetOrAdd(character, compute);

                if (Volatile.Read(ref known[character])) return ascii[character];
                T value = compute(character);
                ascii[character] = value;
                Volatile.Write(ref known[character], true);
                return value;
            }
        }

        /// <summary>Whether something <paramref name="ignore"/>d can start with <paramref name="character"/>.</summary>
        public static bool IgnoreCanStart(TypeSet ignore, char character) =>
            ignore.Count > 0 && ignores.GetOrAdd((ignore, character), key => key.Item1.Any(patternType => TokenCanStart(patternType, key.Item2)));

        // A literal or a pattern type: whether its matcher survives the character, as its TokenParser would.
        private static bool TokenCanStart(object token, char character) =>
            tokens.GetOrAdd((token, character), key =>
            {
                IMatcher matcher = matchers.GetOrAdd(key.Item1, token => token is string literal
                    ? Patterns.Pattern.Literal(literal).Matcher
                    : Patterns.Pattern.GetMatcher((Type)token));
                IMatcher next = matcher.Write(key.Item2);
                return next.Complete || next.Valid;
            });

        private class Search
        {
            private readonly char character;
            private readonly HashSet<object> visited = new HashSet<object>();

            public Search(char character) => this.character = character;

            public bool Type(Type type)
            {
                if (types.TryGetValue((type, character), out bool known) && known) return true;
                if (!visited.Add(type)) return false;

                bool result = ParserHelpers.GetNonterminalImplementations(type).Any(Class);
                if (result) types[(type, character)] = true;
                return result;
            }

            public bool Class(Type type)
            {
                if (!visited.Add(("class", type))) return false;

                return ParserHelpers.GetNonterminalConstructors(type).Any(constructor =>
                {
                    TypeSet ignore = ConstructorParser.GetIgnore(type, constructor);
                    if (IgnoreCanStart(ignore, character)) return true;

                    ParameterInfo[] parameters = constructor.GetParameters();
                    return parameters.Length > 0 && Parameter(parameters[0], ignore);
                });
            }

            public bool Parameter(ParameterInfo parameter, TypeSet ignore)
            {
                if (parameters.TryGetValue((parameter, character), out bool known) && known) return true;

                KeywordAttribute? keyword = parameter.GetCustomAttribute<KeywordAttribute>();
                // A grammar mistake (a keyword on something other than a Token) counts as "can start", so that the
                // parser is created and reports it.
                bool result = keyword is not null
                    ? parameter.ParameterType != typeof(Token) || TokenCanStart(keyword.Value, character)
                    : Value(parameter.GetCustomAttribute<LiteralAttribute>()?.Value, parameter.GetCustomAttribute<PatternAttribute>()?.PatternType, parameter.ParameterType, ignore);

                if (result) parameters[(parameter, character)] = true;
                return result;
            }

            // Mirrors ParserContext.GetParser.
            private bool Value(string? literal, Type? patternType, Type type, TypeSet ignore)
            {
                if (type == typeof(Token))
                {
                    if (literal is not null) return TokenCanStart(literal, character);
                    if (patternType is not null) return TokenCanStart(patternType, character);
                    return true; // A grammar mistake: let the parser be created, to report it.
                }

                if (type.IsGenericType)
                {
                    Type genericType = type.GetGenericTypeDefinition();
                    Type[] arguments = type.GetGenericArguments();

                    if (genericType == typeof(Token<>))
                        return TokenCanStart(arguments[0], character);

                    // A list starts with an item, or with something ignored before it.
                    if (genericType == typeof(IEnumerable<>) || genericType == typeof(Multiple<>) || genericType == typeof(Multiple<,>))
                        return IgnoreCanStart(ignore, character) || Value(literal, patternType, arguments[0], ignore);
                }

                return Type(type);
            }
        }
    }
}

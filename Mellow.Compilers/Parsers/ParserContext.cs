using Mellow.Compilers.Rules;
using Mellow.Compilers.Matchers;
using Mellow.Compilers.Patterns;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.Compilers.Parsers
{
    public class ParserContext
    {
        private readonly Dictionary<Type, BaseParser> typeParsers = new Dictionary<Type, BaseParser>();
        private readonly Dictionary<Type, BaseParser> classParsers = new Dictionary<Type, BaseParser>();
        private readonly Dictionary<(IMatcher, Rule?), TokenParser> tokenParsers = new Dictionary<(IMatcher, Rule?), TokenParser>();

        /// <param name="previous">The character before this one, or <c>'\0'</c> at the start of the input.</param>
        public ParserContext(MatcherSource matcherSource, int index, char character, char previous = '\0')
            : this(matcherSource, index, 0, 0, character, previous) { }

        /// <param name="line">The line of <paramref name="character"/>, counting from 1.</param>
        /// <param name="column">The column of <paramref name="character"/>, counting from 1.</param>
        public ParserContext(MatcherSource matcherSource, int index, int line, int column, char character, char previous = '\0', int previousLine = 0)
        {
            PreviousLine = previousLine;
            MatcherSource = matcherSource;
            Index = index;
            Line = line;
            Column = column;
            Character = character;
            Previous = previous;
        }

        public MatcherSource MatcherSource { get; }
        public int Index { get; }

        /// <summary>The line of <see cref="Character"/>, counting from 1; tokens starting here are given it.</summary>
        public int Line { get; }

        /// <summary>The column of <see cref="Character"/>, counting from 1.</summary>
        public int Column { get; }

        /// <summary>The line of the last character before this one that isn't whitespace, or 0 if there's none (see <see cref="SameLineAttribute"/>).</summary>
        public int PreviousLine { get; }
        public char Character { get; }

        /// <summary>The character before <see cref="Character"/>, or <c>'\0'</c> at the start of the input.</summary>
        public char Previous { get; }

        /// <summary>Every parser written for this character, children before parents where there's no cycle.</summary>
        public List<BaseParser> Written { get; } = new List<BaseParser>();

        /// <summary>
        /// How many parse paths (routes through a rule or list, which share the parsers they point at) were live for
        /// this character. A diagnostic for tests: paths, not parsers, are what multiply when ambiguity isn't merged.
        /// </summary>
        internal int Paths { get; set; }

        /// <summary>
        /// Recomputes the status of every parser written for this character, as a least fixpoint.
        /// </summary>
        /// <remarks>
        /// Left-recursive rules make the parser graph cyclic (e.g. ISum → Addition → ISum), which causes two problems
        /// if each parser's status is simply computed once during the write:
        /// <list type="bullet">
        /// <item>A parser reached again through a cycle is skipped, so its parent sees the placeholder status it was
        /// reset to rather than its final one. Whether "1 + 2 + 3" completes would then depend on traversal order.</item>
        /// <item>A cycle can keep itself "valid" with nothing real behind it (ISum is valid because Addition is, which
        /// is valid because its first operand, ISum, is). Such parsers would never die, and the number of live parsers
        /// would grow with the input.</item>
        /// </list>
        /// Starting every parser at Invalid and raising statuses until nothing changes means a status only holds if
        /// it's grounded in a token matcher. Statuses only move up, so this terminates.
        /// </remarks>
        public void SettleStatuses()
        {
            foreach (BaseParser parser in Written)
                parser.ResetStatus();

            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (BaseParser parser in Written)
                    changed |= parser.RefreshStatus();
            }
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<ParameterInfo, (string? Literal, Rule? NotFollowedBy, Type? PatternType, string? Separator, KeywordAttribute? Keyword)> parameterAttributes = new();

        public BaseParser GetParser(ParameterInfo parameter, TypeSet ignore)
        {
            (string? literal, Rule? notFollowedBy, Type? patternType, string? separator, KeywordAttribute? keyword) = parameterAttributes.GetOrAdd(parameter, parameter =>
            {
                LiteralAttribute? literalAttribute = parameter.GetCustomAttribute<LiteralAttribute>();
                string? notFollowedBy = literalAttribute?.NotFollowedBy;
                return (
                    literalAttribute?.Value,
                    string.IsNullOrEmpty(notFollowedBy) ? null : Rule.Any(notFollowedBy.Select(character => (Rule)character)),
                    parameter.GetCustomAttribute<PatternAttribute>()?.PatternType,
                    parameter.GetCustomAttribute<SeparatorAttribute>()?.Value,
                    parameter.GetCustomAttribute<KeywordAttribute>());
            });

            if (keyword is not null)
            {
                if (parameter.ParameterType != typeof(Token)) throw new Exception("[Keyword] can only be used on a Token parameter");
                return GetKeywordParser(keyword.Value, keyword.WordCharacters);
            }

            if (notFollowedBy is not null)
            {
                if (parameter.ParameterType != typeof(Token) || literal is null) throw new Exception("NotFollowedBy can only be used on a [Literal] Token parameter");
                return GetParser(TokenBuilder.Default, MatcherSource.Get(literal), notFollowedBy);
            }

            return GetParser(literal, patternType, separator, parameter.ParameterType, ignore);
        }

        public BaseParser GetParser(string? literal, Type? patternType, string? separatorLiteral, Type type, TypeSet ignore)
        {
            if (type == typeof(Token))
            {
                if (literal is not null)
                    return GetLiteralParser(literal);

                if (patternType is not null)
                    return GetPatternParser(patternType);

                throw new Exception("Invalid Token parameter");
            }

            if (type.IsGenericType)
            {
                Type genericType = type.GetGenericTypeDefinition();
                Type[] genericArguments = type.GetGenericArguments();

                if (genericType == typeof(Token<>))
                {
                    patternType = genericArguments[0];
                    return GetPatternParser(patternType);
                }

                if (genericType == typeof(IEnumerable<>) || genericType == typeof(Multiple<>))
                {
                    Type itemType = genericArguments[0];
                    if (separatorLiteral is null)
                        return MultipleParser.Create(literal, patternType, itemType, ignore);
                    else
                        return MultipleParser.Create(literal, patternType, separatorLiteral, itemType, typeof(Token), ignore);
                }

                if (genericType == typeof(Multiple<,>))
                {
                    Type itemType = genericArguments[0];
                    Type separatorType = genericArguments[1];
                    return MultipleParser.Create(literal, patternType, separatorLiteral, itemType, separatorType, ignore);
                }
            }

            return GetTypeParser(type);
        }

        /// <summary>
        /// The parser for a class at this position: a <see cref="ClassParser"/> trying each of its constructors, or for
        /// the usual class with just one, that constructor's parser. A ClassParser over one constructor would only pass
        /// its status up, and it would be another parser to prepare, write and settle at every character.
        /// </summary>
        public BaseParser GetClassParser(Type type)
        {
            if (!classParsers.TryGetValue(type, out BaseParser? parser))
            {
                ConstructorInfo[] constructors = ParserHelpers.GetNonterminalConstructors(type);
                parser = constructors.Length == 1 ? new ConstructorParser(type, constructors[0]) : new ClassParser(type);
                classParsers.Add(type, parser);
            }
            return parser;
        }

        public BaseParser GetTypeParser(Type type)
        {
            if (!typeParsers.TryGetValue(type, out BaseParser? parser))
            {
                Type[] implementations = ParserHelpers.GetNonterminalImplementations(type).ToArray();

                //if (classCount == 0) 
                    //throw new Exception($"No definition for type {type}");

                if (implementations.Length == 1)
                {
                    parser = GetClassParser(implementations[0]);
                }
                else
                {
                    parser = new TypeParser(type);
                }
                
                typeParsers.Add(type, parser);
            }
            return parser;
        }

        public TokenParser GetLiteralParser(string literal) => GetParser(TokenBuilder.Default, MatcherSource.Get(literal));

        /// <summary>A literal that only completes if the next character isn't one of <paramref name="wordCharacters"/>.</summary>
        /// <remarks>
        /// A keyword can't start straight after a word character either, so the <c>in</c> of <c>asin</c> isn't read as
        /// the keyword. A keyword parser created here starts at this character, so the check is made once, now.
        /// Every keyword parser for this position shares the same previous character, so caching them is still safe.
        /// </remarks>
        public TokenParser GetKeywordParser(string keyword, Rule wordCharacters) =>
            Index > 0 && wordCharacters.Matches(Previous)
                ? GetParser(TokenBuilder.Default, InvalidMatcher.Instance, wordCharacters)
                : GetParser(TokenBuilder.Default, MatcherSource.Get(keyword), wordCharacters);

        public TokenParser GetPatternParser(Type patternType) => GetParser(TokenBuilder.Get(patternType), MatcherSource.Get(patternType));

        private TokenParser GetParser(ITokenBuilder tokenBuilder, IMatcher matcher, Rule? lookahead = null)
        {
            if (!tokenParsers.TryGetValue((matcher, lookahead), out TokenParser? parser))
            {
                parser = new TokenParser(tokenBuilder, Index, Line, Column, matcher, lookahead);
                tokenParsers.Add((matcher, lookahead), parser);
            }
            return parser;
        }

        public TokenParser GetIgnoreParser(TypeSet typeSet) => GetParser(TokenBuilder.Default, MatcherSource.GetIgnore(typeSet));
    }
}

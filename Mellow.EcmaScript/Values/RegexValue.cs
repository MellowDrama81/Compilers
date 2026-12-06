using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Unicode;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A regular expression, from a <c>/pattern/flags</c> literal or <c>RegExp(pattern, flags)</c>. Standards patterns with
    /// Unicode or case-insensitive backreferences use the ECMAScript matcher. Other patterns use the .NET engine with
    /// ECMAScript pattern translation in standards mode.
    /// </summary>
    public class RegexValue : IValue
    {
        /// <summary>How long one match may run before it's abandoned, so a runaway pattern can't hang the host.</summary>
        public static TimeSpan MatchTimeout { get; } = TimeSpan.FromSeconds(2);

        private sealed record Compiled(Regex Regex, string?[] GroupNames, Func<string, bool>? WholeInputMatcher = null,
            RegExpMatcher? Matcher = null);
        private static readonly Regex wholeInput = new(@"\A[\s\S]*\z", RegexOptions.CultureInvariant, MatchTimeout);

        internal readonly record struct CaptureResult(bool Success, string Value, int Index, int Length);

        internal sealed class MatchResult(string? input, Match? platform, RegExpMatcher.Range?[]? ranges)
        {
            internal MatchResult(Match match) : this(null, match, null) { }
            internal MatchResult(string input, RegExpMatcher.Range?[] ranges) : this(input, null, ranges) { }

            internal int Index => platform?.Index ?? ranges![0]!.Value.Index;
            internal int Length => platform?.Length ?? ranges![0]!.Value.Length;
            internal string Value => platform?.Value ?? input!.Substring(Index, Length);

            internal CaptureResult Capture(int index, bool standards)
            {
                if (platform is not null)
                {
                    Group group = !standards || index == 0 ? platform.Groups[index] : platform.Groups[RegExpTranslation.GroupKey(index)];
                    return new CaptureResult(group.Success, group.Value, group.Index, group.Length);
                }
                return ranges![index] is { } range
                    ? new CaptureResult(true, input!.Substring(range.Index, range.Length), range.Index, range.Length)
                    : new CaptureResult(false, "", 0, 0);
            }
        }

        // Repeated literals share validation and execution state. Standards-mode property reads only need validation.
        private static readonly ConcurrentDictionary<(string Source, string Flags, bool Standards), Lazy<Compiled>> cache = new();

        private Lazy<Compiled> compiled;
        internal Realm? OwnerRealm { get; }
        internal bool LegacyFeatures { get; private set; }
        private static readonly StringValue lastIndexKey = new("lastIndex");
        private int lastIndex;
        private ObjectValue? properties;

        public RegexValue(string source, string flags) : this(source, flags, null) { }

        internal RegexValue(string source, string flags, IValue? prototype)
        {
            Source = source;
            Flags = flags;
            bool standards = Realm.Current.IsStandards;
            if (standards)
            {
                OwnerRealm = Realm.Current;
                LegacyFeatures = true;
            }
            compiled = cache.GetOrAdd((source, flags, standards), key => Compile(key.Source, key.Flags, key.Standards));
            if (standards && prototype is not null) OwnPropertyStore.Prototype = prototype;
            else if (standards) _ = OwnPropertyStore;
        }

        public string Source { get; private set; }
        public string Flags { get; private set; }
        public bool Global => Flags.Contains('g');
        public bool Sticky => Flags.Contains('y');

        internal void DisableLegacyFeatures() => LegacyFeatures = false;

        internal void Recompile(string source, string flags)
        {
            Lazy<Compiled> replacement = cache.GetOrAdd((source, flags, true), key => Compile(key.Source, key.Flags, key.Standards));
            Source = source;
            Flags = flags;
            compiled = replacement;
            LastIndex = 0;
        }
        public int LastIndex
        {
            get
            {
                if (properties is null) return lastIndex;
                double index = Operations.ToIntegerOrInfinity(properties.Get(lastIndexKey, this));
                return (int)Math.Clamp(index, 0, int.MaxValue);
            }
            set
            {
                if (properties is null) lastIndex = value;
                else if (!properties.TrySet(lastIndexKey, new IntegerValue(value), this))
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot assign regular expression lastIndex"));
            }
        }

        internal ObjectValue OwnPropertyStore
        {
            get
            {
                if (properties is not null) return properties;
                properties = new ObjectValue(Realm.Current.RegExpPrototype);
                properties.DefineDataProperty(lastIndexKey, new IntegerValue(lastIndex), true, false, false);
                return properties;
            }
        }

        private Compiled ExecutionPattern
        {
            get
            {
                try { return compiled.Value; }
                catch (ArgumentException exception)
                {
                    throw new ScriptException(new ErrorValue("SyntaxError", exception.Message));
                }
            }
        }

        internal Regex Regex => ExecutionPattern.Regex;

        /// <summary>Group names by group number (index 0 is the whole match), or null for unnamed groups.</summary>
        internal string?[] GroupNames => ExecutionPattern.GroupNames;
        internal int GroupCount => GroupNames.Length - 1;

        public IValue this[IValue key]
        {
            get
            {
                if (properties is not null || Realm.Current.IsStandards) return OwnPropertyStore.Get(key, this);
                if (key is not StringValue name) return UndefinedValue.Instance;
                return name.Value switch
                {
                    "source" => new StringValue(Source),
                    "flags" => new StringValue(Flags),
                    "global" => BooleanValue.From(Global),
                    "ignoreCase" => BooleanValue.From(Flags.Contains('i')),
                    "multiline" => BooleanValue.From(Flags.Contains('m')),
                    "dotAll" => BooleanValue.From(Flags.Contains('s')),
                    "sticky" => BooleanValue.From(Sticky),
                    "unicode" => BooleanValue.From(Flags.Contains('u')),
                    "lastIndex" => new IntegerValue(LastIndex),
                    _ => Builtins.RegexMethods.Get(name.Value),
                };
            }
            set
            {
                if (properties is not null || Realm.Current.IsStandards)
                {
                    if (!OwnPropertyStore.TrySet(key, value, this))
                        throw new ScriptException(new ErrorValue("TypeError", $"Cannot set regular expression property '{key}'"));
                    return;
                }
                if (key is StringValue { Value: "lastIndex" })
                    LastIndex = (int)Math.Clamp(value.AsLong(), 0, int.MaxValue);
                else
                    throw new Exception("Only lastIndex can be set on a regular expression");
            }
        }

        /// <summary>
        /// Finds the next match as JavaScript's <c>exec</c> does: from <see cref="LastIndex"/> for a global or sticky
        /// regex (updating it), otherwise from the start. A sticky regex only matches exactly at <see cref="LastIndex"/>.
        /// </summary>
        internal MatchResult? Exec(string input)
        {
            int last = properties is not null ? LastIndex : 0;
            bool usesLastIndex = Global || Sticky;
            int start = usesLastIndex ? properties is not null ? last : LastIndex : 0;
            if (properties is not null && (Flags.Contains('u') || Flags.Contains('v')) && start > 0 && start < input.Length &&
                char.IsSurrogatePair(input[start - 1], input[start])) start--;

            MatchResult? match = null;
            Compiled pattern = ExecutionPattern;
            if (pattern.Matcher is { } matcher)
            {
                if (matcher.Match(input, start, Sticky, Source, MatchTimeout) is { } ranges) match = new(input, ranges);
            }
            else
            {
                Match? platform = pattern.WholeInputMatcher is { } fast
                    ? start == 0 && fast(input) ? wholeInput.Match(input) : null
                    : start <= input.Length ? pattern.Regex.Match(input, start) : null;
                if (platform is { Success: true }) match = new(platform);
            }
            if (match is null || (Sticky && match.Index != start))
            {
                if (usesLastIndex) LastIndex = 0;
                return null;
            }

            if (usesLastIndex) LastIndex = match.Index + match.Length;
            if (ReferenceEquals(OwnerRealm, Realm.Current))
                OwnerRealm?.IntrinsicRegExpConstructor?.RecordMatch(this, match, input);
            return match;
        }

        /// <summary>
        /// The JavaScript-style result of a match: a list of the whole match and each group (<c>undefined</c> for a group
        /// that didn't take part), with <c>index</c>, <c>input</c> and <c>groups</c> properties.
        /// </summary>
        internal ListValue MatchArray(MatchResult match, string input)
        {
            ListValue result = new ListValue(GroupValues(match));
            if (Realm.Current.IsStandards)
            {
                Define(result, "index", new IntegerValue(match.Index));
                Define(result, "input", new StringValue(input));
                Define(result, "groups", NamedGroups(match));
                if (Flags.Contains('d'))
                {
                    IValue[] indices = Enumerable.Range(0, GroupCount + 1).Select(index =>
                    {
                        CaptureResult group = Capture(match, index);
                        return group.Success ? (IValue)new ListValue([new IntegerValue(group.Index), new IntegerValue(group.Index + group.Length)])
                            : UndefinedValue.Instance;
                    }).ToArray();
                    ListValue all = new(indices);
                    Define(all, "groups", NamedGroups(match, indices));
                    Define(result, "indices", all);
                }
                return result;
            }
            result.Extra = new Dictionary<string, IValue>
            {
                ["index"] = new IntegerValue(match.Index),
                ["input"] = new StringValue(input),
                ["groups"] = NamedGroups(match),
            };
            return result;

            static void Define(ListValue array, string name, IValue value) =>
                ObjectOperations.Define(array, new StringValue(name), new PropertyDescriptor(true, true, value, true), throwing: true);
        }

        private IEnumerable<IValue> GroupValues(MatchResult match) =>
            Enumerable.Range(0, GroupCount + 1).Select(index =>
                Capture(match, index) is { Success: true } group ? (IValue)new StringValue(group.Value) : UndefinedValue.Instance);

        internal CaptureResult Capture(MatchResult match, int index) => match.Capture(index, OwnerRealm is not null);

        /// <summary>An object of the named groups' values, or <c>undefined</c> if the pattern has no named groups.</summary>
        internal IValue NamedGroups(MatchResult match, IValue[]? indices = null)
        {
            if (GroupNames.All(name => name is null)) return UndefinedValue.Instance;

            ObjectValue groups = new ObjectValue(NullValue.Instance);
            for (int i = 1; i < GroupNames.Length; i++)
            {
                if (GroupNames[i] is not string name) continue;
                StringValue key = new(name);
                if (Capture(match, i) is { Success: true } group)
                    groups.DefineOwn(key, indices is null ? new StringValue(group.Value) : indices[i]);
                else if (Realm.Current.IsStandards && !groups.HasOwn(key)) groups.DefineOwn(key, UndefinedValue.Instance);
            }
            return groups;
        }

        /// <summary>
        /// The text to put in place of <paramref name="match"/>: the result of calling <paramref name="replacement"/>
        /// as <c>(match, group1, ..., index, input[, groups])</c> if it's a function, or else the replacement text with
        /// <c>$&amp;</c>, <c>$1</c>, <c>$&lt;name&gt;</c>, <c>$`</c>, <c>$'</c> and <c>$$</c> expanded, as in JavaScript.
        /// </summary>
        internal string Replacement(Match match, string input, IValue replacement) =>
            Replacement(new MatchResult(match), input, replacement);

        internal string Replacement(MatchResult match, string input, IValue replacement)
        {
            IValue[] groups = GroupValues(match).ToArray();
            IValue named = NamedGroups(match);
            return Replacement(groups, match.Index, input, named, replacement);
        }

        /// <summary>The same for a match found some other way, e.g. a plain-string search (<paramref name="groups"/>[0] is the match).</summary>
        internal static string Replacement(IValue[] groups, int index, string input, IValue named, IValue replacement)
        {
            if (replacement is IFunction function)
            {
                List<IValue> arguments = new List<IValue>(groups) { new IntegerValue(index), new StringValue(input) };
                if (named is not UndefinedValue) arguments.Add(named);
                return function.Call(UndefinedValue.Instance, arguments).AsString();
            }

            return ExpandReplacement(replacement.AsString(), groups, index, input, named);
        }

        private static void Append(StringBuilder result, char value) => Append(result, value.ToString());

        private static void Append(StringBuilder result, string value) => Append(result, value, 0, value.Length);

        // Reject an oversized expansion before allocating it, so the caller sees a catchable RangeError.
        private static void Append(StringBuilder result, string value, int start, int count)
        {
            Operations.RequireStringLength((long)result.Length + count);
            result.Append(value, start, count);
        }
        private static string ExpandReplacement(string template, IValue[] groups, int index, string input, IValue named)
        {
            string matched = groups[0].AsString();
            StringBuilder result = new StringBuilder();
            for (int i = 0; i < template.Length; i++)
            {
                if (template[i] != '$' || i + 1 == template.Length)
                {
                    Append(result, template[i]);
                    continue;
                }

                char next = template[i + 1];
                switch (next)
                {
                    case '$': Append(result, '$'); i++; break;
                    case '&': Append(result, matched); i++; break;
                    case '`': Append(result, input, 0, index); i++; break;
                    case '\'':
                        int end = Math.Min(input.Length, index + matched.Length);
                        Append(result, input, end, input.Length - end);
                        i++;
                        break;
                    case '<' when named is not UndefinedValue:
                        int close = template.IndexOf('>', i + 2);
                        if (close < 0) { Append(result, '$'); break; }
                        IValue value = named[new StringValue(template[(i + 2)..close])];
                        if (value is not UndefinedValue) Append(result, value.AsString());
                        i = close;
                        break;
                    case >= '0' and <= '9':
                        // $1..$99: use two digits if that's a valid group, as JavaScript does.
                        int one = next - '0';
                        bool hasTwo = i + 2 < template.Length && char.IsAsciiDigit(template[i + 2]);
                        int two = hasTwo ? one * 10 + (template[i + 2] - '0') : -1;
                        if (hasTwo && two >= 1 && two < groups.Length)
                        {
                            if (groups[two] is not UndefinedValue) Append(result, groups[two].AsString());
                            i += 2;
                        }
                        else if (one >= 1 && one < groups.Length)
                        {
                            if (groups[one] is not UndefinedValue) Append(result, groups[one].AsString());
                            i += 1;
                        }
                        else
                        {
                            Append(result, '$');
                        }
                        break;
                    default:
                        Append(result, '$');
                        break;
                }
            }
            return result.ToString();
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"/{Source}/{Flags}";

        private static Lazy<Compiled> Compile(string source, string flags, bool standards)
        {
            string supported = standards ? "dgimsuvy" : "gimsuy";
            if (flags.Any(flag => !supported.Contains(flag)) || flags.Distinct().Count() != flags.Length ||
                flags.Contains('u') && flags.Contains('v'))
            {
                string message = $"Invalid regular expression flags '{flags}'";
                if (standards) throw new ScriptException(new ErrorValue("SyntaxError", message));
                throw new Exception($"{message} in /{source}/{flags}");
            }

            try
            {
                if (standards)
                {
                    RegexPattern.Validate(new SourceText(source, null), 0, source.Length,
                        flags.Contains('u') || flags.Contains('v'), flags.Contains('v'));
                    return new Lazy<Compiled>(() =>
                    {
                        (string translated, string?[] captures, Func<string, bool>? fast, RegExpMatcher? matcher) =
                            new RegExpTranslation(source, flags).Translate();
                        return new Compiled(new Regex(translated, RegexOptions.CultureInvariant, MatchTimeout), captures, fast, matcher);
                    });
                }
                RegexOptions options = RegexOptions.CultureInvariant;
                if (flags.Contains('i')) options |= RegexOptions.IgnoreCase;
                if (flags.Contains('m')) options |= RegexOptions.Multiline;
                if (flags.Contains('s')) options |= RegexOptions.Singleline;
                (string pattern, string?[] names) = Translate(source);
                Compiled legacy = new(new Regex(pattern, options, MatchTimeout), names);
                return new Lazy<Compiled>(() => legacy);
            }
            catch (Exception exception) when (exception is ArgumentException or EcmaSyntaxException)
            {
                if (standards) throw new ScriptException(new ErrorValue("SyntaxError", exception.Message));
                throw new Exception($"Invalid regular expression /{source}/: {exception.Message}");
            }
        }

        /// <summary>
        /// Rewrites named groups <c>(?&lt;name&gt;...)</c> as plain numbered groups, recording their names, and
        /// <c>\k&lt;name&gt;</c> as <c>\k&lt;number&gt;</c>. .NET numbers unnamed groups before named ones, whereas
        /// JavaScript numbers all groups left to right; without this, <c>$1</c> and <c>m[1]</c> would disagree with JavaScript.
        /// </summary>
        private static (string Pattern, string?[] Names) Translate(string source)
        {
            // First pass: find every capturing group, in order, and its name if it has one.
            List<string?> names = new List<string?> { null };
            bool inClass = false;
            for (int i = 0; i < source.Length; i++)
            {
                char character = source[i];
                if (character == '\\') { i++; continue; }
                if (inClass) { inClass = character != ']'; continue; }
                if (character == '[') { inClass = true; continue; }
                if (character != '(') continue;

                if (i + 1 < source.Length && source[i + 1] == '?')
                {
                    if (IsNamedGroup(source, i, out string? name, out _)) names.Add(name);
                    // (?: (?= (?! (?<= (?<! don't capture.
                }
                else
                {
                    names.Add(null);
                }
            }

            // Second pass: rewrite named groups and named backreferences.
            StringBuilder pattern = new StringBuilder(source.Length);
            inClass = false;
            for (int i = 0; i < source.Length; i++)
            {
                char character = source[i];
                if (character == '\\' && i + 1 < source.Length)
                {
                    if (!inClass && source[i + 1] == 'k' && i + 2 < source.Length && source[i + 2] == '<')
                    {
                        int close = source.IndexOf('>', i + 3);
                        int number = close < 0 ? -1 : names.IndexOf(source[(i + 3)..close]);
                        if (number > 0)
                        {
                            pattern.Append("\\k<").Append(number.ToString(CultureInfo.InvariantCulture)).Append('>');
                            i = close;
                            continue;
                        }
                    }
                    pattern.Append(character).Append(source[i + 1]);
                    i++;
                    continue;
                }

                if (inClass) inClass = character != ']';
                else if (character == '[') inClass = true;
                else if (character == '(' && IsNamedGroup(source, i, out _, out int nameEnd))
                {
                    pattern.Append('(');
                    i = nameEnd;
                    continue;
                }

                pattern.Append(character);
            }

            return (pattern.ToString(), names.ToArray());
        }

        /// <summary>Whether <c>(</c> at <paramref name="open"/> starts <c>(?&lt;name&gt;</c>; <paramref name="nameEnd"/> is the index of its <c>&gt;</c>.</summary>
        private static bool IsNamedGroup(string source, int open, out string? name, out int nameEnd)
        {
            name = null;
            nameEnd = -1;
            if (open + 3 >= source.Length || source[open + 1] != '?' || source[open + 2] != '<') return false;
            if (source[open + 3] == '=' || source[open + 3] == '!') return false;   // lookbehind

            nameEnd = source.IndexOf('>', open + 3);
            if (nameEnd < 0) return false;
            name = source[(open + 3)..nameEnd];
            return true;
        }
    }
}

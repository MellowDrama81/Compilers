using Mellow.EcmaScript.Operators;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A regular expression, from a <c>/pattern/flags</c> literal or <c>RegExp(pattern, flags)</c>. Matching uses .NET's
    /// engine, adapted to behave like JavaScript where they differ (group numbering, <c>lastIndex</c>, replacement
    /// strings and <c>split</c>).
    /// </summary>
    public class RegexValue : IValue
    {
        /// <summary>How long one match may run before it's abandoned, so a runaway pattern can't hang the host.</summary>
        public static TimeSpan MatchTimeout { get; } = TimeSpan.FromSeconds(2);

        private sealed record Compiled(Regex Regex, string?[] GroupNames);

        // Patterns are compiled once per (source, flags), since a literal in a loop is evaluated many times.
        private static readonly ConcurrentDictionary<(string Source, string Flags), Compiled> cache = new();

        private readonly Compiled compiled;
        private static readonly StringValue lastIndexKey = new("lastIndex");
        private int lastIndex;
        private ObjectValue? properties;

        public RegexValue(string source, string flags)
        {
            Source = source;
            Flags = flags;
            ValidateFlags(source, flags);
            compiled = cache.GetOrAdd((source, flags), key => Compile(key.Source, key.Flags));
            if (Realm.Current.IsStandards) _ = OwnPropertyStore;
        }

        public string Source { get; }
        public string Flags { get; }
        public bool Global => Flags.Contains('g');
        public bool Sticky => Flags.Contains('y');
        public int LastIndex
        {
            get
            {
                if (properties is null) return lastIndex;
                double index = properties.Get(lastIndexKey, this).AsDouble();
                return double.IsNaN(index) ? 0 : (int)Math.Clamp(Math.Truncate(index), 0, int.MaxValue);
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

        internal Regex Regex => compiled.Regex;

        /// <summary>Group names by group number (index 0 is the whole match), or null for unnamed groups.</summary>
        internal string?[] GroupNames => compiled.GroupNames;
        internal int GroupCount => compiled.GroupNames.Length - 1;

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
        internal Match? Exec(string input)
        {
            bool usesLastIndex = Global || Sticky;
            int start = usesLastIndex ? LastIndex : 0;

            Match? match = start <= input.Length ? Regex.Match(input, start) : null;
            if (match is null || !match.Success || (Sticky && match.Index != start))
            {
                if (usesLastIndex) LastIndex = 0;
                return null;
            }

            if (usesLastIndex) LastIndex = match.Index + match.Length;
            return match;
        }

        /// <summary>
        /// The JavaScript-style result of a match: a list of the whole match and each group (<c>undefined</c> for a group
        /// that didn't take part), with <c>index</c>, <c>input</c> and <c>groups</c> properties.
        /// </summary>
        internal ListValue MatchArray(Match match, string input)
        {
            ListValue result = new ListValue(GroupValues(match));
            result.Extra = new Dictionary<string, IValue>
            {
                ["index"] = new IntegerValue(match.Index),
                ["input"] = new StringValue(input),
                ["groups"] = NamedGroups(match),
            };
            return result;
        }

        private IEnumerable<IValue> GroupValues(Match match) =>
            Enumerable.Range(0, GroupCount + 1).Select(i => match.Groups[i].Success ? (IValue)new StringValue(match.Groups[i].Value) : UndefinedValue.Instance);

        /// <summary>An object of the named groups' values, or <c>undefined</c> if the pattern has no named groups.</summary>
        internal IValue NamedGroups(Match match)
        {
            if (GroupNames.All(name => name is null)) return UndefinedValue.Instance;

            ObjectValue groups = new ObjectValue(UndefinedValue.Instance);
            for (int i = 1; i < GroupNames.Length; i++)
            {
                if (GroupNames[i] is string name && match.Groups[i].Success)
                    groups[new StringValue(name)] = new StringValue(match.Groups[i].Value);
            }
            return groups;
        }

        /// <summary>
        /// The text to put in place of <paramref name="match"/>: the result of calling <paramref name="replacement"/>
        /// as <c>(match, group1, ..., index, input[, groups])</c> if it's a function, or else the replacement text with
        /// <c>$&amp;</c>, <c>$1</c>, <c>$&lt;name&gt;</c>, <c>$`</c>, <c>$'</c> and <c>$$</c> expanded, as in JavaScript.
        /// </summary>
        internal string Replacement(Match match, string input, IValue replacement)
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

        private static string ExpandReplacement(string template, IValue[] groups, int index, string input, IValue named)
        {
            string matched = groups[0].AsString();
            StringBuilder result = new StringBuilder();
            for (int i = 0; i < template.Length; i++)
            {
                if (template[i] != '$' || i + 1 == template.Length)
                {
                    result.Append(template[i]);
                    continue;
                }

                char next = template[i + 1];
                switch (next)
                {
                    case '$': result.Append('$'); i++; break;
                    case '&': result.Append(matched); i++; break;
                    case '`': result.Append(input, 0, index); i++; break;
                    case '\'': result.Append(input, index + matched.Length, input.Length - index - matched.Length); i++; break;
                    case '<' when named is not UndefinedValue:
                        int close = template.IndexOf('>', i + 2);
                        if (close < 0) { result.Append('$'); break; }
                        IValue value = named[new StringValue(template[(i + 2)..close])];
                        if (value is not UndefinedValue) result.Append(value.AsString());
                        i = close;
                        break;
                    case >= '0' and <= '9':
                        // $1..$99: use two digits if that's a valid group, as JavaScript does.
                        int one = next - '0';
                        bool hasTwo = i + 2 < template.Length && char.IsAsciiDigit(template[i + 2]);
                        int two = hasTwo ? one * 10 + (template[i + 2] - '0') : -1;
                        if (hasTwo && two >= 1 && two < groups.Length)
                        {
                            if (groups[two] is not UndefinedValue) result.Append(groups[two].AsString());
                            i += 2;
                        }
                        else if (one >= 1 && one < groups.Length)
                        {
                            if (groups[one] is not UndefinedValue) result.Append(groups[one].AsString());
                            i += 1;
                        }
                        else
                        {
                            result.Append('$');
                        }
                        break;
                    default:
                        result.Append('$');
                        break;
                }
            }
            return result.ToString();
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => $"/{Source}/{Flags}";

        private static void ValidateFlags(string source, string flags)
        {
            foreach (char flag in flags)
            {
                if ("gimsuy".IndexOf(flag) < 0 || flags.IndexOf(flag) != flags.LastIndexOf(flag))
                    throw new Exception($"Invalid regular expression flags '{flags}' in /{source}/{flags}");
            }
        }

        private static Compiled Compile(string source, string flags)
        {
            RegexOptions options = RegexOptions.CultureInvariant;
            if (flags.Contains('i')) options |= RegexOptions.IgnoreCase;
            if (flags.Contains('m')) options |= RegexOptions.Multiline;
            if (flags.Contains('s')) options |= RegexOptions.Singleline;

            (string pattern, string?[] names) = Translate(source);
            try
            {
                return new Compiled(new Regex(pattern, options, MatchTimeout), names);
            }
            catch (ArgumentException exception)
            {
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

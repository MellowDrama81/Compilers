using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;
using System.Text;
using System.Text.RegularExpressions;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// Built-in methods available on every string: <c>"a,b".split(",")</c>. Strings are immutable, so these all return
    /// new values. They follow JavaScript's semantics unless noted.
    /// </summary>
    public static partial class StringMethods
    {
        private static readonly Dictionary<string, NativeFunction> methods = new[]
        {
            // Searching. The search text may be a string or a character.
            Method("indexOf", (text, args) =>
                new IntegerValue(text.IndexOf(Search(args), Arguments.Position(args, 1, text.Length, 0), StringComparison.Ordinal))),
            Method("lastIndexOf", (text, args) => new IntegerValue(text.LastIndexOf(Search(args), StringComparison.Ordinal))),
            Method("includes", (text, args) => BooleanValue.From(text.Contains(Search(args), StringComparison.Ordinal))),
            Method("startsWith", (text, args) => BooleanValue.From(text.StartsWith(Search(args), StringComparison.Ordinal))),
            Method("endsWith", (text, args) => BooleanValue.From(text.EndsWith(Search(args), StringComparison.Ordinal))),

            // Extracting
            Method("charAt", (text, args) =>
            {
                int index = Arguments.Integer(args, 0, 0);
                return new StringValue(index >= 0 && index < text.Length ? text[index].ToString() : "");
            }),
            Method("slice", (text, args) =>
            {
                int start = Arguments.Position(args, 0, text.Length, 0);
                int end = Arguments.Position(args, 1, text.Length, text.Length);
                return new StringValue(end > start ? text[start..end] : "");
            }),
            // Unlike slice, substring treats negative positions as 0 and swaps the ends if they're reversed.
            Method("substring", (text, args) =>
            {
                int start = Math.Clamp(Arguments.Integer(args, 0, 0), 0, text.Length);
                int end = Math.Clamp(Arguments.Integer(args, 1, text.Length), 0, text.Length);
                if (start > end) (start, end) = (end, start);
                return new StringValue(text[start..end]);
            }),
            // The separator may be a string or a regular expression; the optional second argument limits the count.
            Method("split", (text, args) =>
            {
                List<string?> parts;
                if (Arguments.IsMissing(args, 0)) parts = new List<string?> { text };
                else if (Arguments.Get(args, 0) is RegexValue regex) parts = SplitByRegex(text, regex);
                else
                {
                    string separator = Search(args);
                    parts = (separator.Length == 0
                        ? text.Select(character => character.ToString())
                        : text.Split(separator)).ToList<string?>();
                }

                int limit = Arguments.IsMissing(args, 1) ? int.MaxValue : Math.Max(0, Arguments.Integer(args, 1, 0));
                return new ListValue(parts.Take(limit).Select(part => part is null ? UndefinedValue.Instance : (IValue)new StringValue(part)));
            }),

            // Regular expression searches. A string argument is used as a pattern, as in JavaScript.
            Method("search", (text, args) =>
            {
                Match match = ToRegex(Arguments.Get(args, 0)).Regex.Match(text);
                return new IntegerValue(match.Success ? match.Index : -1);
            }),
            // Without the g flag: the first match, like exec. With it: every matched string. null if nothing matches.
            Method("match", (text, args) =>
            {
                RegexValue regex = ToRegex(Arguments.Get(args, 0));
                if (!regex.Global)
                {
                    Match? first = regex.Exec(text);
                    return first is null ? NullValue.Instance : regex.MatchArray(first, text);
                }

                regex.LastIndex = 0;
                IValue[] all = regex.Regex.Matches(text).Select(match => (IValue)new StringValue(match.Value)).ToArray();
                return all.Length == 0 ? NullValue.Instance : new ListValue(all);
            }),
            // Every match, as a list of match results (JavaScript returns an iterator). Needs the g flag.
            Method("matchAll", (text, args) =>
            {
                RegexValue regex = ToRegex(Arguments.Get(args, 0), defaultFlags: "g");
                if (!regex.Global) throw new Exception("matchAll needs a regular expression with the g flag");
                return new ListValue(regex.Regex.Matches(text, Math.Min(regex.LastIndex, text.Length))
                    .Select(match => (IValue)regex.MatchArray(match, text)).ToArray());
            }),

            // Transforming
            Method("toUpperCase", (text, args) => new StringValue(text.ToUpperInvariant())),
            Method("toLowerCase", (text, args) => new StringValue(text.ToLowerInvariant())),
            Method("trim", (text, args) => new StringValue(text.Trim())),
            Method("trimStart", (text, args) => new StringValue(text.TrimStart())),
            Method("trimEnd", (text, args) => new StringValue(text.TrimEnd())),
            Method("padStart", (text, args) => new StringValue(Pad(text, args, atStart: true))),
            Method("padEnd", (text, args) => new StringValue(Pad(text, args, atStart: false))),
            Method("repeat", (text, args) =>
            {
                int count = Arguments.Integer(args, 0, 0);
                if (count < 0) throw new Exception("repeat count must not be negative");
                return new StringValue(string.Concat(Enumerable.Repeat(text, count)));
            }),
            // The search may be a string (first occurrence only) or a regular expression (every match with the g flag).
            // The replacement may be text, in which $&, $1, $<name>, $`, $' and $$ are expanded, or a function called
            // as (match, group1, ..., index, input[, groups]), as in JavaScript.
            Method("replace", (text, args) =>
            {
                IValue replacement = Arguments.Get(args, 1);
                IValue search = Arguments.Get(args, 0);
                if (Realm.Current.IsStandards && !Operations.IsNullish(search))
                {
                    IValue method = search[SymbolValue.Replace];
                    if (method is IFunction replace)
                        return replace.Call(search, [new StringValue(text), replacement]);
                    if (!Operations.IsNullish(method))
                        throw new ScriptException(new ErrorValue("TypeError", "Symbol.replace is not callable"));
                }
                if (search is RegexValue regex && !Realm.Current.IsStandards)
                    return new StringValue(ReplaceByRegex(text, regex, replacement, all: regex.Global));
                return new StringValue(ReplaceText(text, Search(args), replacement, all: false));
            }),
            // Like replace, but every occurrence. A regular expression must have the g flag, as in JavaScript.
            Method("replaceAll", (text, args) =>
            {
                IValue replacement = Arguments.Get(args, 1);
                if (Arguments.Get(args, 0) is RegexValue regex)
                {
                    if (!regex.Global) throw new Exception("replaceAll needs a regular expression with the g flag");
                    return new StringValue(ReplaceByRegex(text, regex, replacement, all: true));
                }
                return new StringValue(ReplaceText(text, Search(args), replacement, all: true));
            }),
            Method("concat", (text, args) => new StringValue(text + string.Concat(args.Select(argument => argument.AsString())))),
        }.Concat(AddedMethods()).ToDictionary(method => method.Name);

        /// <summary>The built-in method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> Names => methods.Keys;

        private static NativeFunction Method(string name, Func<string, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation((PrimitiveObject.Unwrap(thisValue) as StringValue)?.Value
                    ?? throw new Exception($"{name} called on something that isn't a string"), args));

        private static string Search(IReadOnlyList<IValue> args) => Arguments.Text(args, 0, "undefined");

        private static RegexValue ToRegex(IValue value, string defaultFlags = "") => value switch
        {
            RegexValue regex => regex,
            UndefinedValue => new RegexValue("(?:)", defaultFlags),
            _ => new RegexValue(value.AsString(), defaultFlags),
        };

        internal static string ReplaceByRegex(string text, RegexValue regex, IValue replacement, bool all)
        {
            if (!all)
            {
                Match? match = regex.Exec(text);
                if (match is null) return text;
                return text[..match.Index] + regex.Replacement(match, text, replacement) + text[(match.Index + match.Length)..];
            }

            regex.LastIndex = 0;
            return regex.Regex.Replace(text, match => regex.Replacement(match, text, replacement));
        }

        private static string ReplaceText(string text, string search, IValue replacement, bool all)
        {
            StringBuilder result = new StringBuilder();
            int position = 0;
            while (position <= text.Length)
            {
                int index = text.IndexOf(search, position, StringComparison.Ordinal);
                if (index < 0) break;

                IValue[] groups = { new StringValue(search) };
                result.Append(text, position, index - position)
                      .Append(RegexValue.Replacement(groups, index, text, UndefinedValue.Instance, replacement));

                if (search.Length == 0)
                {
                    // An empty search matches between every character: "ab".replaceAll("", "-") is "-a-b-".
                    if (index < text.Length) result.Append(text[index]);
                    position = index + 1;
                }
                else
                {
                    position = index + search.Length;
                }

                if (!all) break;
            }

            if (position <= text.Length) result.Append(text, position, text.Length - position);
            return result.ToString();
        }

        /// <summary>
        /// Splits at each match of <paramref name="regex"/>, following JavaScript: captured groups are included in the
        /// result (undefined for one that didn't take part), and an empty match doesn't split at the very start or end.
        /// </summary>
        private static List<string?> SplitByRegex(string text, RegexValue regex)
        {
            if (text.Length == 0)
                return regex.Regex.Match(text) is { Success: true } ? new List<string?>() : new List<string?> { "" };

            List<string?> parts = new List<string?>();
            int previousEnd = 0, position = 0;
            while (position < text.Length)
            {
                Match match = regex.Regex.Match(text, position);
                if (!match.Success || match.Index >= text.Length) break;

                int end = match.Index + match.Length;
                if (end == previousEnd)
                {
                    // An empty match right where the last piece ended doesn't split again.
                    position = match.Index + 1;
                    continue;
                }

                parts.Add(text[previousEnd..match.Index]);
                for (int group = 1; group <= regex.GroupCount; group++)
                    parts.Add(match.Groups[group].Success ? match.Groups[group].Value : null);

                previousEnd = end;
                position = match.Length == 0 ? end + 1 : end;
            }

            parts.Add(text[previousEnd..]);
            return parts;
        }

        private static string Pad(string text, IReadOnlyList<IValue> args, bool atStart)
        {
            int length = Arguments.Integer(args, 0, 0);
            string fill = Arguments.Text(args, 1, " ");
            if (length <= text.Length || fill.Length == 0) return text;

            int needed = length - text.Length;
            string padding = string.Concat(Enumerable.Repeat(fill, needed / fill.Length + 1))[..needed];
            return atStart ? padding + text : text + padding;
        }
    }
}

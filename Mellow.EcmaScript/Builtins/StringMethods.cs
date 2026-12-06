using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Runtime;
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
                new IntegerValue(text.IndexOf(Search(args), Realm.Current.IsStandards ? ClampPosition(args, 1, text.Length, 0) :
                    Arguments.Position(args, 1, text.Length, 0), StringComparison.Ordinal))),
            Method("lastIndexOf", (text, args) =>
            {
                string search = Search(args);
                if (!Realm.Current.IsStandards) return new IntegerValue(text.LastIndexOf(search, StringComparison.Ordinal));
                double position = Operations.ToArithmetic(Arguments.Get(args, 1)).AsDouble();
                int start = double.IsNaN(position) ? text.Length : (int)Math.Clamp(Math.Truncate(position), 0, text.Length);
                if (search.Length == 0) return new IntegerValue(start);
                int prefix = (int)Math.Min((long)start + search.Length, text.Length);
                return new IntegerValue(text.AsSpan(0, prefix).LastIndexOf(search.AsSpan(), StringComparison.Ordinal));
            }),
            Method("includes", (text, args) =>
            {
                string search = NonRegExpSearch(args);
                int start = Realm.Current.IsStandards ? ClampPosition(args, 1, text.Length, 0) : 0;
                return BooleanValue.From(text.IndexOf(search, start, StringComparison.Ordinal) >= 0);
            }),
            Method("startsWith", (text, args) =>
            {
                string search = NonRegExpSearch(args);
                int start = Realm.Current.IsStandards ? ClampPosition(args, 1, text.Length, 0) : 0;
                return BooleanValue.From(text.AsSpan(start).StartsWith(search, StringComparison.Ordinal));
            }),
            Method("endsWith", (text, args) =>
            {
                string search = NonRegExpSearch(args);
                int end = Realm.Current.IsStandards ? ClampPosition(args, 1, text.Length, text.Length) : text.Length;
                return BooleanValue.From(text.AsSpan(0, end).EndsWith(search, StringComparison.Ordinal));
            }),

            // Extracting
            Method("charAt", (text, args) =>
            {
                double index = Realm.Current.IsStandards ? Operations.ToIntegerOrInfinity(Arguments.Get(args, 0)) : Arguments.Integer(args, 0, 0);
                return new StringValue(index >= 0 && index < text.Length ? text[(int)index].ToString() : "");
            }),
            Method("slice", (text, args) =>
            {
                int start = SlicePosition(args, 0, text.Length, 0);
                int end = SlicePosition(args, 1, text.Length, text.Length);
                return new StringValue(end > start ? text[start..end] : "");
            }),
            // Unlike slice, substring treats negative positions as 0 and swaps the ends if they're reversed.
            Method("substring", (text, args) =>
            {
                int start = ClampPosition(args, 0, text.Length, 0);
                int end = ClampPosition(args, 1, text.Length, text.Length);
                if (start > end) (start, end) = (end, start);
                return new StringValue(text[start..end]);
            }),
            // The separator may be a string or a regular expression; the optional second argument limits the count.
            RegexOperation("split", 2, SymbolValue.Split, (text, args) =>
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
            RegexOperation("search", 1, SymbolValue.Search, (text, args) =>
            {
                Match match = ToRegex(Arguments.Get(args, 0)).Regex.Match(text);
                return new IntegerValue(match.Success ? match.Index : -1);
            }),
            // Without the g flag: the first match, like exec. With it: every matched string. null if nothing matches.
            RegexOperation("match", 1, SymbolValue.Match, (text, args) =>
            {
                RegexValue regex = ToRegex(Arguments.Get(args, 0));
                if (!regex.Global)
                {
                    RegexValue.MatchResult? first = regex.Exec(text);
                    return first is null ? NullValue.Instance : regex.MatchArray(first, text);
                }

                regex.LastIndex = 0;
                IValue[] all = regex.Regex.Matches(text).Select(match => (IValue)new StringValue(match.Value)).ToArray();
                return all.Length == 0 ? NullValue.Instance : new ListValue(all);
            }),
            // Every match, as a list of match results (JavaScript returns an iterator). Needs the g flag.
            RegexOperation("matchAll", 1, SymbolValue.MatchAll, (text, args) =>
            {
                RegexValue regex = ToRegex(Arguments.Get(args, 0), defaultFlags: "g");
                if (!regex.Global) throw new Exception("matchAll needs a regular expression with the g flag");
                return new ListValue(regex.Regex.Matches(text, Math.Min(regex.LastIndex, text.Length))
                    .Select(match => (IValue)regex.MatchArray(new RegexValue.MatchResult(match), text)).ToArray());
            }),

            // Transforming
            Method("toUpperCase", (text, args) => new StringValue(Realm.Current.IsStandards
                ? UnicodeText.ChangeCase(text, upper: true) : text.ToUpperInvariant())),
            Method("toLowerCase", (text, args) => new StringValue(Realm.Current.IsStandards
                ? UnicodeText.ChangeCase(text, upper: false) : text.ToLowerInvariant())),
            Method("trim", (text, args) => new StringValue(Realm.Current.IsStandards ? Operations.TrimNumericText(text) : text.Trim())),
            Method("trimStart", (text, args) => new StringValue(Realm.Current.IsStandards
                ? Operations.TrimWhitespace(text, leading: true, trailing: false) : text.TrimStart())),
            Method("trimEnd", (text, args) => new StringValue(Realm.Current.IsStandards
                ? Operations.TrimWhitespace(text, leading: false, trailing: true) : text.TrimEnd())),
            Method("padStart", (text, args) => new StringValue(Pad(text, args, atStart: true))),
            Method("padEnd", (text, args) => new StringValue(Pad(text, args, atStart: false))),
            Method("repeat", (text, args) =>
            {
                if (Realm.Current.IsStandards)
                {
                    double repetitions = Operations.ToIntegerOrInfinity(Arguments.Get(args, 0));
                    if (repetitions < 0 || double.IsPositiveInfinity(repetitions))
                        throw EnvironmentRecord.Error("RangeError", "Invalid repeat count");
                    if (text.Length == 0 || repetitions == 0) return new StringValue("");
                    double outputLength = repetitions * text.Length;
                    if (outputLength > Operations.MaxStringLength)
                        throw EnvironmentRecord.Error("RangeError", "Repeated string exceeds the maximum length");
                    return new StringValue(string.Create((int)outputLength, text, (destination, word) =>
                    {
                        for (int index = 0; index < destination.Length; index += word.Length)
                            word.AsSpan().CopyTo(destination[index..]);
                    }));
                }
                int count = Arguments.Integer(args, 0, 0);
                if (count < 0) throw new Exception("repeat count must not be negative");
                return new StringValue(string.Concat(Enumerable.Repeat(text, count)));
            }),
            // The search may be a string (first occurrence only) or a regular expression (every match with the g flag).
            // The replacement may be text, in which $&, $1, $<name>, $`, $' and $$ are expanded, or a function called
            // as (match, group1, ..., index, input[, groups]), as in JavaScript.
            RegexOperation("replace", 2, SymbolValue.Replace, (text, args) =>
            {
                IValue replacement = Arguments.Get(args, 1);
                IValue search = Arguments.Get(args, 0);
                if (search is RegexValue regex)
                    return new StringValue(ReplaceByRegex(text, regex, replacement, all: regex.Global));
                return new StringValue(ReplaceText(text, Search(args), replacement, all: false));
            }),
            // Like replace, but every occurrence. A regular expression must have the g flag, as in JavaScript.
            RegexOperation("replaceAll", 2, SymbolValue.Replace, (text, args) =>
            {
                IValue replacement = Arguments.Get(args, 1);
                if (Arguments.Get(args, 0) is RegexValue regex)
                {
                    if (!regex.Global) throw new Exception("replaceAll needs a regular expression with the g flag");
                    return new StringValue(ReplaceByRegex(text, regex, replacement, all: true));
                }
                return new StringValue(ReplaceText(text, Search(args), replacement, all: true));
            }),
            Method("concat", (text, args) =>
            {
                System.Text.StringBuilder result = new(text);
                foreach (IValue argument in args) Operations.AppendChecked(result, argument.AsString());
                return new StringValue(result.ToString());
            }),
        }.Concat(AddedMethods()).ToDictionary(method => method.Name);

        /// <summary>The built-in method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> Names => methods.Keys;

        internal static IEnumerable<NativeFunction> LegacyMethods()
        {
            yield return Method("substr", (text, args) =>
            {
                int start = SlicePosition(args, 0, text.Length, 0);
                int count = ClampPosition(args, 1, text.Length - start, text.Length - start);
                return new StringValue(text.Substring(start, count));
            });
            yield return Html("anchor", "a", "name");
            yield return Html("big", "big");
            yield return Html("blink", "blink");
            yield return Html("bold", "b");
            yield return Html("fixed", "tt");
            yield return Html("fontcolor", "font", "color");
            yield return Html("fontsize", "font", "size");
            yield return Html("italics", "i");
            yield return Html("link", "a", "href");
            yield return Html("small", "small");
            yield return Html("strike", "strike");
            yield return Html("sub", "sub");
            yield return Html("sup", "sup");

            static NativeFunction Html(string name, string tag, string? attribute = null) => new(name, (receiver, args) =>
            {
                if (Operations.IsNullish(receiver)) throw EnvironmentRecord.Error("TypeError", $"{name} requires a receiver");
                string text = receiver.AsString();
                string attrs = attribute is null ? "" : $" {attribute}=\"{Arguments.Get(args, 0).AsString().Replace("\"", "&quot;", StringComparison.Ordinal)}\"";
                return new StringValue($"<{tag}{attrs}>{text}</{tag}>");
            }) { Arity = attribute is null ? 0 : 1 };
        }

        private static int ClampPosition(IReadOnlyList<IValue> args, int index, int length, int fallback)
        {
            if (!Realm.Current.IsStandards) return Math.Clamp(Arguments.Integer(args, index, fallback), 0, length);
            return Arguments.IsMissing(args, index) ? fallback :
                (int)Math.Clamp(Operations.ToIntegerOrInfinity(args[index]), 0, length);
        }

        private static int SlicePosition(IReadOnlyList<IValue> args, int index, int length, int fallback)
        {
            if (!Realm.Current.IsStandards) return Arguments.Position(args, index, length, fallback);
            if (Arguments.IsMissing(args, index)) return fallback;
            double position = Operations.ToIntegerOrInfinity(args[index]);
            return (int)Math.Clamp(position < 0 ? length + position : position, 0, length);
        }

        private static string NonRegExpSearch(IReadOnlyList<IValue> args)
        {
            if (Realm.Current.IsStandards && StandardsRegExp.IsRegExp(Arguments.Get(args, 0)))
                throw EnvironmentRecord.Error("TypeError", "A regular expression is not a string search value");
            return Search(args);
        }

        private static NativeFunction Method(string name, Func<string, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (receiver, args) =>
            {
                if (!Realm.Current.IsStandards)
                    return implementation((PrimitiveObject.Unwrap(receiver) as StringValue)?.Value
                        ?? throw new Exception($"{name} called on something that isn't a string"), args);
                if (name is "toString" or "valueOf")
                {
                    IValue unwrapped = PrimitiveObject.Unwrap(receiver);
                    if (unwrapped is not (StringValue or CharacterValue))
                        throw new ScriptException(new ErrorValue("TypeError", $"{name} requires a string"));
                    return implementation(unwrapped.AsString(), args);
                }
                if (Operations.IsNullish(receiver)) throw new ScriptException(new ErrorValue("TypeError", $"{name} requires a receiver"));
                return implementation(receiver.AsString(), args);
            })
            {
                Arity = name switch
                {
                    "slice" or "substr" or "substring" => 2,
                    "toString" or "valueOf" or "trim" or "trimStart" or "trimEnd" or "trimLeft" or "trimRight" or "toUpperCase" or
                    "toLowerCase" or "toLocaleUpperCase" or "toLocaleLowerCase" or "isWellFormed" or "toWellFormed" or "normalize" => 0,
                    _ => 1,
                },
            };

        private static NativeFunction RegexOperation(string name, int arity, SymbolValue symbol,
            Func<string, IReadOnlyList<IValue>, IValue> legacy) => new(name, (receiver, args) =>
        {
            if (!Realm.Current.IsStandards)
                return legacy((PrimitiveObject.Unwrap(receiver) as StringValue)?.Value
                    ?? throw new Exception($"{name} called on something that isn't a string"), args);
            if (Operations.IsNullish(receiver))
                throw new ScriptException(new ErrorValue("TypeError", $"{name} requires a receiver"));
            IValue search = Arguments.Get(args, 0);
            IValue extra = Arguments.Get(args, 1);
            bool all = name is "replaceAll" or "matchAll";
            if (PropertyAccess.IsObject(search))
            {
                if (all && StandardsRegExp.IsRegExp(search))
                {
                    IValue modifiers = PropertyAccess.Get(search, new StringValue("flags"), search);
                    if (Operations.IsNullish(modifiers) || !modifiers.AsString().Contains('g'))
                        throw new ScriptException(new ErrorValue("TypeError", $"{name} requires a global regular expression"));
                }
                IValue method = PropertyAccess.Get(search, symbol, search);
                if (method is IFunction callable)
                    return callable.Call(search, arity == 1 ? [receiver] : [receiver, extra]);
                if (!Operations.IsNullish(method))
                    throw new ScriptException(new ErrorValue("TypeError", $"Symbol method for {name} is not callable"));
            }
            string text = receiver.AsString();
            if (symbol == SymbolValue.Replace)
            {
                string pattern = search.AsString();
                IValue replacement = extra is IFunction ? extra : new StringValue(extra.AsString());
                return new StringValue(ReplaceText(text, pattern, replacement, all));
            }
            if (symbol == SymbolValue.Split)
            {
                uint limit = extra is UndefinedValue ? uint.MaxValue : unchecked((uint)Operations.ToInt32(extra));
                string separator = search.AsString();
                if (limit == 0) return new ListValue([]);
                if (search is UndefinedValue) return new ListValue([new StringValue(text)]);
                IEnumerable<string> parts = separator.Length == 0 ? text.Select(character => character.ToString()) : text.Split(separator);
                return new ListValue(parts.Take((int)Math.Min(limit, int.MaxValue)).Select(part => (IValue)new StringValue(part)));
            }
            IFunction constructor = Realm.Current.IntrinsicRegExpConstructor!;
            IValue regex = CallOperations.Construct(constructor, [search, all ? new StringValue("g") : UndefinedValue.Instance], constructor);
            if (PropertyAccess.Get(regex, symbol, regex) is not IFunction fallback)
                throw new ScriptException(new ErrorValue("TypeError", $"The RegExp method for {name} is not callable"));
            return fallback.Call(regex, [new StringValue(text)]);
        }) { Arity = arity };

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
                RegexValue.MatchResult? match = regex.Exec(text);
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
                string expansion = RegexValue.Replacement(groups, index, text, UndefinedValue.Instance, replacement);
                Operations.RequireStringLength((long)result.Length + (index - position) + expansion.Length);
                result.Append(text, position, index - position).Append(expansion);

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
            if (Realm.Current.IsStandards) return StandardPad(text, args, atStart);
            int length = Arguments.Integer(args, 0, 0);
            string fill = Arguments.Text(args, 1, " ");
            if (length <= text.Length || fill.Length == 0) return text;

            int needed = length - text.Length;
            string padding = string.Concat(Enumerable.Repeat(fill, needed / fill.Length + 1))[..needed];
            return atStart ? padding + text : text + padding;
        }

        // StringPaddingBuiltinsImpl and StringPad: the fill string is converted only when padding is needed.
        private static string StandardPad(string text, IReadOnlyList<IValue> args, bool atStart)
        {
            double maxLength = Math.Min(Math.Max(Operations.ToIntegerOrInfinity(Arguments.Get(args, 0)), 0), 9007199254740991);
            if (maxLength <= text.Length) return text;
            string fill = Arguments.Text(args, 1, " ");
            if (fill.Length == 0) return text;
            Operations.RequireStringLength((long)maxLength);
            int needed = (int)maxLength - text.Length;
            return string.Create((int)maxLength, (text, fill, needed, atStart), static (span, state) =>
            {
                (string source, string filler, int count, bool start) = state;
                Span<char> padding = start ? span[..count] : span[source.Length..];
                for (int index = 0; index < count; index += filler.Length)
                    filler.AsSpan(0, Math.Min(filler.Length, count - index)).CopyTo(padding[index..]);
                source.AsSpan().CopyTo(start ? span[count..] : span);
            });
        }
    }
}

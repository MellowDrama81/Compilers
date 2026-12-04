using System.Globalization;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed record IntlLocaleId(string Language, string? Script, string? Region, string[] Variants,
    SortedDictionary<char, string[]> Extensions)
{
    private static IntlData Data => IntlData.Current;
    private static readonly Lazy<Dictionary<string, (IntlLocaleId Original, IntlLocaleId Preferred)[]>> aliases = new(LanguageAliases);
    internal string BaseName => Join(Language, Script, Region, string.Join('-', Variants));
    private static readonly Lazy<HashSet<string>> available = new(() => CultureInfo.GetCultures(CultureTypes.AllCultures)
        .Select(culture => culture.Name).Where(name => name.Length != 0).ToHashSet(StringComparer.OrdinalIgnoreCase));

    internal static IReadOnlyList<IntlLocaleId> CanonicalizeList(IValue locales)
    {
        if (locales is UndefinedValue) return [];
        if (locales is IntlLocaleValue locale) return [locale.Locale];
        if (locales is StringValue or CharacterValue) return [Parse(locales.AsString())];
        IValue array = Conversions.ToObject(locales);
        double numericLength = Operations.ToIntegerOrInfinity(Read(array, "length"));
        long length = (long)Math.Clamp(numericLength, 0, 9007199254740991d);
        List<IntlLocaleId> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (long index = 0; index < length; index++)
        {
            StringValue key = new(index.ToString(CultureInfo.InvariantCulture));
            if (!Operations.In(key, array)) continue;
            IValue entry = PropertyAccess.Get(array, key, array);
            if (entry is not (StringValue or CharacterValue) && !PropertyAccess.IsObject(entry))
                throw TypeError("Each locale must be a string or an object");
            IntlLocaleId canonical = entry is IntlLocaleValue existing ? existing.Locale : Parse(entry.AsString());
            if (seen.Add(canonical.ToString())) result.Add(canonical);
        }
        return result;
    }

    internal static IntlLocaleId Parse(string text)
    {
        if (text.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-')) throw InvalidLocale(text);
        string[] parts = text.ToLowerInvariant().Split('-');
        int next = 0;
        IntlLocaleId locale = ReadBase(parts, ref next);
        while (next < parts.Length)
        {
            string marker = parts[next++];
            if (marker.Length != 1 || !char.IsAsciiLetterOrDigit(marker[0]) || locale.Extensions.ContainsKey(marker[0]))
                throw InvalidLocale(text);
            char singleton = marker[0];
            int start = next;
            while (next < parts.Length && IsSubtag(parts[next], singleton == 'x' ? 1 : 2)) next++;
            if (start == next) throw InvalidLocale(text);
            string[] extension = parts[start..next];
            locale.Extensions.Add(singleton, singleton switch
            {
                'u' => CanonicalUnicodeExtension(extension),
                't' => CanonicalTransformedExtension(extension),
                _ => extension,
            });
        }
        return CanonicalBase(locale);
    }

    private static IntlLocaleId ReadBase(string[] parts, ref int index)
    {
        if (index >= parts.Length || !IsLanguage(parts[index])) throw InvalidLocale(string.Join('-', parts));
        string language = parts[index++];
        string? script = index < parts.Length && IsScript(parts[index]) ? Title(parts[index++]) : null;
        string? region = index < parts.Length && IsRegion(parts[index]) ? parts[index++].ToUpperInvariant() : null;
        List<string> variants = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        while (index < parts.Length && IsVariant(parts[index]))
        {
            string variant = parts[index++];
            if (!seen.Add(variant)) throw InvalidLocale(string.Join('-', parts));
            variants.Add(variant);
        }
        return new IntlLocaleId(language, script, region, variants.ToArray(), []);
    }

    private static IntlLocaleId CanonicalBase(IntlLocaleId locale)
    {
        string language = locale.Language;
        string? script = locale.Script;
        string? region = locale.Region;
        List<string> variants = [.. locale.Variants];
        HashSet<string> seen = new(StringComparer.Ordinal);
        while (seen.Add(Join(language, script, region, string.Join('-', variants.Order(StringComparer.Ordinal)))))
        {
            IEnumerable<(IntlLocaleId Original, IntlLocaleId Preferred)> candidates = aliases.Value.GetValueOrDefault(language, []);
            if (language != "und")
                candidates = candidates.Concat(aliases.Value.GetValueOrDefault("und", [])
                    .Where(alias => alias.Original.Script is not null || alias.Original.Region is not null || alias.Original.Variants.Length != 0));
            (IntlLocaleId original, IntlLocaleId preferred) = candidates.FirstOrDefault(alias =>
                (alias.Original.Script is null || alias.Original.Script == script) &&
                (alias.Original.Region is null || alias.Original.Region == region) &&
                alias.Original.Variants.All(variants.Contains));
            if (original is null) break;
            if (original.Language != "und" || preferred.Language != "und") language = preferred.Language;
            if (original.Script is not null || script is null) script = preferred.Script;
            if (original.Region is not null || region is null) region = preferred.Region;
            variants.RemoveAll(variant => original.Variants.Contains(variant, StringComparer.Ordinal));
            variants.AddRange(preferred.Variants.Where(variant => !variants.Contains(variant, StringComparer.Ordinal)));
        }
        if (script is not null && Data.ScriptAliases.TryGetValue(script.ToLowerInvariant(), out string? preferredScript))
            script = preferredScript;
        if (region is not null && Data.RegionAliases.TryGetValue(region.ToLowerInvariant(), out string[]? preferredRegions))
        {
            IntlLocaleId maximized = Maximize(new IntlLocaleId(language, script, null, [], []));
            region = preferredRegions.Contains(maximized.Region, StringComparer.Ordinal) ? maximized.Region : preferredRegions[0];
        }
        string[] order = variants.Select(variant => Data.VariantAliases.GetValueOrDefault(variant, variant))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return locale with { Language = language, Script = script, Region = region, Variants = order };
    }

    private static Dictionary<string, (IntlLocaleId Original, IntlLocaleId Preferred)[]> LanguageAliases()
    {
        List<(IntlLocaleId Original, IntlLocaleId Preferred)> rules = [];
        foreach ((string key, string value) in Data.LanguageAliases)
        {
            IntlLocaleId? source = ReadExact(key);
            IntlLocaleId? replacement = ReadExact(value);
            if (source is not null && replacement is not null && source.BaseName != replacement.BaseName)
                rules.Add((source, replacement));
        }
        // Keep the historical canonical form of the deprecated Eastern Armenian variant.
        rules.Add((ReadExact("hy-arevela")!, ReadExact("hy")!));
        return rules.GroupBy(rule => rule.Original.Language).ToDictionary(group => group.Key, group => group
            .OrderByDescending(rule => rule.Original.Variants.Length + (rule.Original.Script is null ? 0 : 1) +
                (rule.Original.Region is null ? 0 : 1)).ToArray());

        static IntlLocaleId? ReadExact(string value)
        {
            string[] parts = value.ToLowerInvariant().Split('-');
            if (!IsLanguage(parts[0])) return null;
            int next = 0;
            IntlLocaleId id = ReadBase(parts, ref next);
            return next == parts.Length ? id : null;
        }
    }

    private static string[] CanonicalUnicodeExtension(string[] parts)
    {
        int index = 0;
        SortedSet<string> attributes = new(StringComparer.Ordinal);
        while (index < parts.Length && parts[index].Length >= 3) attributes.Add(parts[index++]);
        SortedDictionary<string, string> keywords = new(StringComparer.Ordinal);
        while (index < parts.Length)
        {
            string key = parts[index++];
            if (key.Length != 2 || !char.IsAsciiLetter(key[1])) throw InvalidLocale(string.Join('-', parts));
            int start = index;
            while (index < parts.Length && parts[index].Length >= 3) index++;
            key = Data.KeyAliases.GetValueOrDefault(key, key);
            string type = CanonicalType(key, string.Join('-', parts[start..index]));
            keywords.TryAdd(key, type == "true" ? "" : type);
        }
        return attributes.Concat(Fields(keywords)).ToArray();
    }

    private static string[] CanonicalTransformedExtension(string[] parts)
    {
        int index = 0;
        IntlLocaleId? language = null;
        if (!IsTransformedKey(parts[0])) language = CanonicalBase(ReadBase(parts, ref index));
        SortedDictionary<string, string> fields = new(StringComparer.Ordinal);
        while (index < parts.Length)
        {
            string key = parts[index++];
            if (!IsTransformedKey(key)) throw InvalidLocale(string.Join('-', parts));
            int start = index;
            while (index < parts.Length && parts[index].Length >= 3) index++;
            if (start == index) throw InvalidLocale(string.Join('-', parts));
            fields.TryAdd(key, CanonicalType(key, string.Join('-', parts[start..index])));
        }
        IEnumerable<string> languageTags = language is null ? [] : language.BaseName.ToLowerInvariant().Split('-');
        return languageTags.Concat(Fields(fields)).ToArray();
    }

    private static IEnumerable<string> Fields(IEnumerable<KeyValuePair<string, string>> fields)
    {
        foreach ((string key, string type) in fields)
        {
            yield return key;
            if (type.Length == 0) continue;
            foreach (string part in type.Split('-')) yield return part;
        }
    }

    internal static string CanonicalType(string key, string type)
    {
        if (Data.TypeAliases.TryGetValue(key, out Dictionary<string, string>? types))
            type = types.GetValueOrDefault(type, type);
        if (key is "sd" or "rg")
        {
            type = Data.SubdivisionAliases.GetValueOrDefault(type, type);
            if (type.Length == 2 && type.All(char.IsAsciiLetter)) type += "zzzz";
        }
        return type;
    }

    internal static IntlLocaleId Maximize(IntlLocaleId locale)
    {
        if (locale.Language != "und" && locale.Script is not null and not "Zzzz" && locale.Region is not null and not "ZZ")
            return locale;
        string? script = locale.Script == "Zzzz" ? null : locale.Script;
        string? region = locale.Region == "ZZ" ? null : locale.Region;
        string language = locale.Language;
        string? likely = null;
        foreach (string key in new[]
        {
            Join(language, script, region), Join(language, region), Join(language, script), language,
            Join("und", script, region), Join("und", script), Join("und", region),
        })
        {
            if (key == "und" && language != "und") continue;
            if (Data.LikelySubtags.TryGetValue(key.ToLowerInvariant(), out likely)) break;
        }
        if (likely is null) return locale;
        string[] parts = likely.Split('-');
        return locale with { Language = language == "und" ? parts[0] : language, Script = script ?? parts[1], Region = region ?? parts[2] };
    }

    internal static IntlLocaleId Minimize(IntlLocaleId locale)
    {
        IntlLocaleId maximal = Maximize(locale);
        foreach ((string? script, string? region) in new[]
        {
            ((string?)null, (string?)null), (null, maximal.Region), (maximal.Script, null),
        })
        {
            IntlLocaleId candidate = maximal with { Script = script, Region = region };
            IntlLocaleId expanded = Maximize(candidate);
            if (expanded.Language == maximal.Language && expanded.Script == maximal.Script && expanded.Region == maximal.Region)
                return candidate;
        }
        return maximal;
    }

    internal string? UnicodeValue(string key)
    {
        if (!Extensions.TryGetValue('u', out string[]? tags)) return null;
        for (int index = 0; index < tags.Length; index++)
        {
            if (tags[index] != key) continue;
            int end = index + 1;
            while (end < tags.Length && tags[end].Length >= 3) end++;
            return end == index + 1 ? "true" : string.Join('-', tags[(index + 1)..end]);
        }
        return null;
    }

    internal IntlLocaleId WithUnicodeOptions(IEnumerable<KeyValuePair<string, string>> options)
    {
        List<string> combined = [];
        foreach ((string key, string value) in options)
        {
            combined.Add(key);
            combined.AddRange(value.Split('-'));
        }
        if (combined.Count == 0) return this;
        if (Extensions.TryGetValue('u', out string[]? previous))
        {
            int attributes = 0;
            while (attributes < previous.Length && previous[attributes].Length >= 3) attributes++;
            combined.InsertRange(0, previous[..attributes]);
            combined.AddRange(previous[attributes..]);
        }
        SortedDictionary<char, string[]> extensions = new(Extensions);
        extensions['u'] = CanonicalUnicodeExtension(combined.ToArray());
        return this with { Extensions = extensions };
    }

    internal string? SupportedBase()
    {
        string candidate = BaseName;
        if (Variants.Length == 0 && Region is not null && Script is null &&
            Data.LikelySubtags.TryGetValue(candidate.ToLowerInvariant(), out string? regional) &&
            Data.LikelySubtags.TryGetValue(Language, out string? defaultLocale))
        {
            string regionalScript = regional.Split('-')[1];
            if (regionalScript != defaultLocale.Split('-')[1] && available.Value.Contains(Language + "-" + regionalScript))
                return candidate;
        }
        while (true)
        {
            if (available.Value.Contains(candidate)) return candidate;
            int separator = candidate.LastIndexOf('-');
            if (separator < 0) return null;
            candidate = candidate[..separator];
        }
    }

    internal static CultureInfo Culture(IReadOnlyList<IntlLocaleId> locales)
    {
        foreach (IntlLocaleId locale in locales)
            if (locale.SupportedBase() is string name) return CultureInfo.GetCultureInfo(name);
        return CultureInfo.GetCultureInfo(IntlMethods.DefaultLocale);
    }

    public override string ToString()
    {
        List<string> parts = [BaseName];
        foreach ((char key, string[] value) in Extensions)
        {
            if (key == 'x') continue;
            parts.Add(key.ToString());
            parts.AddRange(value);
        }
        if (Extensions.TryGetValue('x', out string[]? privateUse))
        {
            parts.Add("x");
            parts.AddRange(privateUse);
        }
        return string.Join('-', parts);
    }

    internal static bool IsLanguage(string text) => text.Length is 2 or 3 or >= 5 and <= 8 && text.All(char.IsAsciiLetter);
    internal static bool IsScript(string text) => text.Length == 4 && text.All(char.IsAsciiLetter);
    internal static bool IsRegion(string text) => text.Length == 2 && text.All(char.IsAsciiLetter) || text.Length == 3 && text.All(char.IsAsciiDigit);
    internal static bool IsVariant(string text) => IsSubtag(text, 5) || text.Length == 4 && char.IsAsciiDigit(text[0]) && IsSubtag(text, 4);
    internal static bool IsType(string text) => text.Split('-').All(part => IsSubtag(part, 3));
    private static bool IsTransformedKey(string text) => text.Length == 2 && char.IsAsciiLetter(text[0]) && char.IsAsciiDigit(text[1]);
    private static bool IsSubtag(string text, int min) => text.Length >= min && text.Length <= 8 && text.All(char.IsAsciiLetterOrDigit);
    internal static string Title(string text) => char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant();
    private static string Join(params string?[] parts) => string.Join('-', parts.Where(part => !string.IsNullOrEmpty(part)));
    internal static IValue Read(IValue obj, string key) => PropertyAccess.Get(obj, new StringValue(key), obj);
    internal static ScriptException TypeError(string message) => new(new ErrorValue("TypeError", message));
    internal static ScriptException InvalidLocale(string text) => new(new ErrorValue("RangeError", $"Invalid language tag '{text}'"));
}

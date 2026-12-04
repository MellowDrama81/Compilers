using System.IO.Compression;
using System.Text.Json;

namespace Mellow.EcmaScript.Unicode;

internal static class IntlFormats
{
    private static readonly Lazy<ZipArchive> archive = new(() =>
        new ZipArchive(typeof(IntlFormats).Assembly.GetManifestResourceStream("Mellow.EcmaScript.Unicode.IntlFormats")
            ?? throw new InvalidOperationException("Unicode locale format data is missing")));
    private static readonly Lazy<Dictionary<string, string>> parents = new(() => Load("parents"));
    private static readonly Lazy<Dictionary<string, string>> metazones = new(() => Load("metazones"));
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<string, string>> loaded = new();

    internal static string? Metazone(string zone) => metazones.Value.GetValueOrDefault(zone);

    internal static string? Read(string locale, string key, bool includeRoot = true)
    {
        foreach (string entry in ParentChain(locale))
        {
            if (entry == "root" && !includeRoot) break;
            if (loaded.GetOrAdd(entry, Load).TryGetValue(key, out string? value)) return value;
        }
        return null;
    }

    internal static IEnumerable<KeyValuePair<string, string>> Prefix(string locale, string prefix)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (string entry in ParentChain(locale))
            foreach ((string key, string value) in loaded.GetOrAdd(entry, Load))
                if (key.StartsWith(prefix, StringComparison.Ordinal) && seen.Add(key))
                    yield return new KeyValuePair<string, string>(key[prefix.Length..], value);
    }

    private static IEnumerable<string> ParentChain(string locale)
    {
        bool checkedLikelyScript = false;
        while (true)
        {
            yield return locale;
            if (locale == "root") yield break;
            if (parents.Value.TryGetValue(locale, out string? inherited)) locale = inherited;
            else
            {
                if (!checkedLikelyScript)
                {
                    checkedLikelyScript = true;
                    string[] parts = locale.Split('-');
                    if (parts.Length == 2 && parts[1].Length is 2 or 3 &&
                        IntlData.Current.LikelySubtags.TryGetValue(locale.ToLowerInvariant(), out string? likely) &&
                        IntlData.Current.LikelySubtags.TryGetValue(parts[0], out string? common) &&
                        likely.Split('-')[1] != common.Split('-')[1])
                    {
                        locale = likely;
                        continue;
                    }
                }
                int separator = locale.LastIndexOf('-');
                locale = separator < 0 ? "root" : locale[..separator];
            }
        }
    }

    private static Dictionary<string, string> Load(string locale)
    {
        ZipArchive formats = archive.Value;
        // Entry streams share the manifest stream's seek position.
        lock (formats)
        {
            ZipArchiveEntry? entry = formats.GetEntry(locale + ".json");
            if (entry is null) return new Dictionary<string, string>(StringComparer.Ordinal);
            using Stream input = entry.Open();
            return JsonSerializer.Deserialize<Dictionary<string, string>>(input) ??
                throw new InvalidOperationException($"Unicode locale format data for {locale} is empty");
        }
    }
}

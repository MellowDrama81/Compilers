using System.IO.Compression;
using System.Text.Json;

namespace Mellow.EcmaScript.Unicode;

internal static class RegExpUnicodeData
{
    private sealed record Data(Dictionary<string, string> Aliases, Dictionary<string, int[][]> Sets,
        Dictionary<string, string[]> Strings, Dictionary<int, int> Folds);

    private static readonly Lazy<Data> data = new(Load);
    private static readonly Lazy<int[][]> foldingGroups = new(() => data.Value.Folds
        .GroupBy(pair => pair.Value, pair => pair.Key).Select(group => group.Append(group.Key).ToArray()).ToArray());

    internal static IEnumerable<int[]> FoldingGroups => foldingGroups.Value;

    internal static int Canonicalize(int code) => data.Value.Folds.GetValueOrDefault(code, code);

    internal static (IEnumerable<(int Start, int End)> Ranges, string[] Strings) Property(string expression)
    {
        if (expression.StartsWith("General_Category=", StringComparison.Ordinal))
            expression = "gc=" + expression["General_Category=".Length..];
        else if (expression.StartsWith("Script=", StringComparison.Ordinal))
            expression = "sc=" + expression["Script=".Length..];
        else if (expression.StartsWith("Script_Extensions=", StringComparison.Ordinal))
            expression = "scx=" + expression["Script_Extensions=".Length..];
        Data unicode = data.Value;
        string name = unicode.Aliases[expression];
        return (unicode.Sets[name].Select(range => (range[0], range[1])),
            unicode.Strings.TryGetValue(name, out string[]? strings) ? strings : []);
    }

    private static Data Load()
    {
        using Stream embedded = typeof(RegExpUnicodeData).Assembly.GetManifestResourceStream("Mellow.EcmaScript.Unicode.RegExpData")
            ?? throw new InvalidOperationException("Unicode RegExp data is missing");
        using GZipStream decompressed = new(embedded, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Data>(decompressed, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Unicode RegExp data is empty");
    }
}

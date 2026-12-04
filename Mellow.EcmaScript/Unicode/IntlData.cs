using System.IO.Compression;
using System.Text.Json;

namespace Mellow.EcmaScript.Unicode;

internal sealed record IntlData(
    Dictionary<string, string> LanguageAliases,
    Dictionary<string, string> ScriptAliases,
    Dictionary<string, string[]> RegionAliases,
    Dictionary<string, string> VariantAliases,
    Dictionary<string, string> SubdivisionAliases,
    Dictionary<string, string> KeyAliases,
    Dictionary<string, Dictionary<string, string>> TypeAliases,
    Dictionary<string, string[]> Values,
    Dictionary<string, string> LikelySubtags,
    Dictionary<string, Dictionary<string, string>> WeekData,
    Dictionary<string, string[]> HourCycles,
    Dictionary<string, string> NumberingSystems,
    Dictionary<string, int> CurrencyFractions,
    Dictionary<string, string> TimeZones,
    Dictionary<string, string[]> RegionalTimeZones,
    Dictionary<string, Dictionary<string, string>> Cardinals,
    Dictionary<string, Dictionary<string, string>> Ordinals,
    Dictionary<string, Dictionary<string, string>> PluralRanges)
{
    private static readonly Lazy<IntlData> data = new(Load);
    internal static IntlData Current => data.Value;

    private static IntlData Load()
    {
        using Stream embedded = typeof(IntlData).Assembly.GetManifestResourceStream("Mellow.EcmaScript.Unicode.IntlData")
            ?? throw new InvalidOperationException("Unicode locale data is missing");
        using GZipStream decompressed = new(embedded, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<IntlData>(decompressed, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Unicode locale data is empty");
    }
}

using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Mellow.EcmaScript.Unicode;

internal static class UnicodeText
{
    private const int cased = 1, caseIgnorable = 2, softDotted = 4;
    private static readonly Lazy<CaseData> caseData = new(Load);

    internal static char UppercaseCodeUnit(char code) =>
        caseData.Value.Upper.TryGetValue(code, out string? upper) && upper.Length == 1 ? upper[0] : code;

    internal static string ChangeCase(string text, bool upper, string locale = "")
    {
        if (text.Length == 0) return text;
        CaseData data = caseData.Value;
        List<int> points = new(text.Length);
        for (int offset = 0; offset < text.Length;)
        {
            if (Rune.TryGetRuneAt(text, offset, out Rune rune))
            {
                points.Add(rune.Value);
                offset += rune.Utf16SequenceLength;
            }
            else points.Add(text[offset++]);
        }

        Dictionary<int, string> mapping = upper ? data.Upper : data.Lower;
        StringBuilder result = new(text.Length);
        for (int index = 0; index < points.Count; index++)
        {
            int code = points[index];
            if (data.Conditional.TryGetValue(code, out CaseRule[]? rules))
            {
                CaseRule? rule = rules.FirstOrDefault(rule => (rule.Locale.Length == 0 || rule.Locale == locale) &&
                    InContext(rule.Context, index));
                if (rule is not null)
                {
                    result.Append(upper ? rule.Upper : rule.Lower);
                    continue;
                }
            }
            if (mapping.TryGetValue(code, out string? converted)) result.Append(converted);
            else if (code <= char.MaxValue) result.Append((char)code);
            else result.Append(new Rune(code));
        }
        return result.ToString();

        bool InContext(string context, int index) => context switch
        {
            "" => true,
            "Final_Sigma" => AdjacentCased(index, -1) && !AdjacentCased(index, 1),
            "After_Soft_Dotted" => MarkMatch(index, -1, code => Has(code, softDotted)),
            "More_Above" => MarkMatch(index, 1, code => CombiningClass(code) == 230),
            "Before_Dot" => MarkMatch(index, 1, code => code == 0x0307),
            "Not_Before_Dot" => !MarkMatch(index, 1, code => code == 0x0307),
            "After_I" => MarkMatch(index, -1, code => code == 'I'),
            _ => throw new InvalidOperationException($"Unsupported Unicode casing context '{context}'"),
        };

        bool AdjacentCased(int start, int direction)
        {
            for (int i = start + direction; i >= 0 && i < points.Count; i += direction)
                if (!Has(points[i], caseIgnorable)) return Has(points[i], cased);
            return false;
        }

        bool MarkMatch(int start, int direction, Predicate<int> matches)
        {
            for (int i = start + direction; i >= 0 && i < points.Count; i += direction)
            {
                int code = points[i];
                if (matches(code)) return true;
                if (CombiningClass(code) is 0 or 230) return false;
            }
            return false;
        }

        int CombiningClass(int code) => data.Classes.GetValueOrDefault(code);
        bool Has(int code, int property) => (data.Properties.GetValueOrDefault(code) & property) != 0;
    }

    internal static string Normalize(string text, NormalizationForm form = NormalizationForm.FormC)
    {
        // Normalize each scalar run independently and preserve unmatched UTF-16 code units.
        StringBuilder? output = null;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i])) continue;
            if (char.IsSurrogatePair(text, i)) { i++; continue; }
            (output ??= new StringBuilder(text.Length)).Append(text[start..i].Normalize(form)).Append(text[i]);
            start = i + 1;
        }
        return output is null ? text.Normalize(form) : output.Append(text[start..].Normalize(form)).ToString();
    }

    private sealed record CaseRule(string Locale, string Context, string Upper, string Lower);
    private sealed record CaseData(Dictionary<int, string> Upper, Dictionary<int, string> Lower, Dictionary<int, int> Classes,
        Dictionary<int, int> Properties, Dictionary<int, CaseRule[]> Conditional);

    private static CaseData Load()
    {
        using Stream embedded = typeof(UnicodeText).Assembly.GetManifestResourceStream("Mellow.EcmaScript.Unicode.CaseData")
            ?? throw new InvalidOperationException("Unicode case data is missing");
        using GZipStream decompressed = new(embedded, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<CaseData>(decompressed, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Unicode case data is empty");
    }
}

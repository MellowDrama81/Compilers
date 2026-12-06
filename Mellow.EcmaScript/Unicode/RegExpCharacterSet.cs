using System.Globalization;
using System.Text;

namespace Mellow.EcmaScript.Unicode;

internal sealed class RegExpCharacterSet
{
    private static readonly Lazy<int[][]> legacyFoldingGroups = new(() => Enumerable.Range(0, 65536)
        .GroupBy(CanonicalizeLegacy).Where(group => group.Count() > 1).Select(group => group.ToArray()).ToArray());
    private static readonly Lazy<Dictionary<int, int[]>> unicodeFoldingGroups = new(() =>
        RegExpUnicodeData.FoldingGroups.SelectMany(group => group.Select(member => (member, group)))
            .ToDictionary(entry => entry.member, entry => entry.group));

    private readonly (int Start, int End)[] ranges;
    private readonly HashSet<string> strings;
    private readonly bool foldedStrings;
    private int[][]? stringAlternatives;
    internal bool CanMatchEmpty => strings.Contains("");
    internal bool HasStrings => strings.Count != 0;
    internal bool FoldedStrings => foldedStrings;
    internal int[][] StringAlternatives => LazyInitializer.EnsureInitialized(ref stringAlternatives, () => strings
        .Where(text => text.Length != 0).OrderBy(text => text, StringComparer.Ordinal)
        .Select(text => CodePoints(text).ToArray()).OrderByDescending(points => points.Length).ToArray());

    internal RegExpCharacterSet(IEnumerable<(int Start, int End)> ranges, IEnumerable<string>? strings = null,
        bool foldedStrings = false)
    {
        List<(int Start, int End)> merged = [];
        foreach ((int start, int end) in ranges.OrderBy(range => range.Start))
        {
            if (merged.Count > 0 && start <= merged[^1].End + 1)
                merged[^1] = (merged[^1].Start, Math.Max(end, merged[^1].End));
            else merged.Add((start, end));
        }
        this.ranges = merged.ToArray();
        this.strings = strings is null ? new(StringComparer.Ordinal) : new(strings, StringComparer.Ordinal);
        this.foldedStrings = foldedStrings;
    }

    internal static RegExpCharacterSet Empty { get; } = new([]);
    internal static RegExpCharacterSet Range(int start, int end) => new([(start, end)]);

    internal RegExpCharacterSet Union(RegExpCharacterSet other) =>
        new(ranges.Concat(other.ranges), strings.Concat(other.strings), foldedStrings || other.foldedStrings);

    internal RegExpCharacterSet Intersect(RegExpCharacterSet other)
    {
        List<(int, int)> overlap = [];
        int left = 0, right = 0;
        while (left < ranges.Length && right < other.ranges.Length)
        {
            (int start, int end) = ranges[left];
            (int otherStart, int otherEnd) = other.ranges[right];
            int low = Math.Max(start, otherStart), high = Math.Min(end, otherEnd);
            if (low <= high) overlap.Add((low, high));
            if (end < otherEnd) left++;
            else right++;
        }
        return new RegExpCharacterSet(overlap, strings.Intersect(other.strings), foldedStrings);
    }

    internal RegExpCharacterSet Subtract(RegExpCharacterSet other, int maximum) => new(
        Intersect(other.Complement(maximum)).ranges, strings.Except(other.strings), foldedStrings);

    internal RegExpCharacterSet Complement(int maximum)
    {
        List<(int, int)> missing = [];
        int next = 0;
        foreach ((int start, int end) in ranges)
        {
            if (next < start) missing.Add((next, start - 1));
            next = end + 1;
        }
        if (next <= maximum) missing.Add((next, maximum));
        return new RegExpCharacterSet(missing);
    }

    internal RegExpCharacterSet Fold(bool unicode)
    {
        IEnumerable<int[]> groups = unicode ? RegExpUnicodeData.FoldingGroups : legacyFoldingGroups.Value;
        IEnumerable<(int, int)> additions = groups.Where(group => group.Any(Contains))
            .SelectMany(group => group.Select(member => (member, member)));
        if (!unicode || strings.Count == 0)
            return new RegExpCharacterSet(ranges.Concat(additions), strings);
        // Canonicalize before set operations, then emit each character's whole
        // equivalence class without enumerating every casing of a long string.
        IEnumerable<string> canonicalStrings = strings.Select(text => string.Concat(CodePoints(text).Select(code =>
            CodePointText(RegExpUnicodeData.Canonicalize(code)))));
        return new RegExpCharacterSet(ranges.Concat(additions), canonicalStrings, foldedStrings: true);
    }

    internal bool Contains(int value)
    {
        int lower = 0;
        int upper = ranges.Length - 1;
        while (lower <= upper)
        {
            int middle = lower + (upper - lower) / 2;
            (int start, int end) = ranges[middle];
            if (value < start) upper = middle - 1;
            else if (value > end) lower = middle + 1;
            else return true;
        }
        return false;
    }

    internal static int CanonicalizeLegacy(int code)
    {
        char folded = UnicodeText.UppercaseCodeUnit((char)code);
        return code >= 0x80 && folded < 0x80 ? code : folded;
    }

    internal string Pattern(bool unicode)
    {
        List<string> alternatives = [];
        alternatives.AddRange(strings.Where(text => text.Length != 0)
            .OrderByDescending(text => CodePoints(text).Count()).ThenBy(text => text, StringComparer.Ordinal)
            .Select(StringPattern));
        if (!unicode) AppendClass(0, 0xFFFF);
        else
        {
            AppendClass(0, 0xD7FF, 0xE000, 0xFFFF);
            AppendGuardedClass(0xD800, 0xDBFF, "", @"(?![\uDC00-\uDFFF])");
            AppendGuardedClass(0xDC00, 0xDFFF, @"(?<![\uD800-\uDBFF])", "");
            foreach ((int start, int end) in ranges)
                if (end > 0xFFFF) AppendSupplementary(Math.Max(0x10000, start), end);
        }
        if (strings.Contains("")) alternatives.Add("");
        return alternatives.Count == 0 ? "(?!)" : "(?-i:" + string.Join('|', alternatives) + ")";

        string StringPattern(string text) => string.Concat(CodePoints(text).Select(code =>
        {
            if (foldedStrings && unicodeFoldingGroups.Value.TryGetValue(code, out int[]? group))
                return new RegExpCharacterSet(group.Select(member => (member, member))).Pattern(unicode);
            if (code is >= 0xD800 and <= 0xDFFF)
                return Range(code, code).Pattern(unicode);
            return LiteralText(CodePointText(code));
        }));

        void AppendClass(int firstLow, int firstHigh, int secondLow = 1, int secondHigh = 0)
        {
            StringBuilder characters = new();
            foreach ((int start, int end) in ranges)
            {
                AppendRange(characters, Math.Max(start, firstLow), Math.Min(end, firstHigh));
                AppendRange(characters, Math.Max(start, secondLow), Math.Min(end, secondHigh));
            }
            if (characters.Length != 0) alternatives.Add("[" + characters + "]");
        }

        void AppendGuardedClass(int low, int high, string before, string after)
        {
            StringBuilder characters = new();
            foreach ((int start, int end) in ranges)
                AppendRange(characters, Math.Max(start, low), Math.Min(end, high));
            if (characters.Length != 0) alternatives.Add(before + "[" + characters + "]" + after);
        }

        void AppendSupplementary(int start, int end)
        {
            int startHigh = 0xD800 + ((start - 0x10000) >> 10);
            int endHigh = 0xD800 + ((end - 0x10000) >> 10);
            int startLow = 0xDC00 + (start & 0x3FF);
            int endLow = 0xDC00 + (end & 0x3FF);
            if (startHigh == endHigh)
            {
                alternatives.Add(Class(startHigh, startHigh) + Class(startLow, endLow));
                return;
            }
            if (startLow != 0xDC00)
            {
                alternatives.Add(Class(startHigh, startHigh) + Class(startLow, 0xDFFF));
                startHigh++;
            }
            if (endLow != 0xDFFF)
            {
                alternatives.Add(Class(endHigh, endHigh) + Class(0xDC00, endLow));
                endHigh--;
            }
            if (startHigh <= endHigh)
                alternatives.Add(Class(startHigh, endHigh) + Class(0xDC00, 0xDFFF));
        }
    }

    private static string LiteralText(string text) => string.Concat(text.Select(character =>
        @"\u" + ((int)character).ToString("X4", CultureInfo.InvariantCulture)));

    private static string CodePointText(int code) =>
        code <= 0xFFFF ? ((char)code).ToString() : char.ConvertFromUtf32(code);

    private static IEnumerable<int> CodePoints(string text)
    {
        for (int index = 0; index < text.Length; index++)
        {
            if (!char.IsSurrogatePair(text, index)) yield return text[index];
            else
            {
                yield return char.ConvertToUtf32(text, index);
                index++;
            }
        }
    }

    private static string Class(int start, int end)
    {
        StringBuilder characters = new();
        AppendRange(characters, start, end);
        return "[" + characters + "]";
    }

    private static void AppendRange(StringBuilder pattern, int start, int end)
    {
        if (start > end) return;
        pattern.Append(@"\u").Append(start.ToString("X4", CultureInfo.InvariantCulture));
        if (start != end) pattern.Append(@"-\u").Append(end.ToString("X4", CultureInfo.InvariantCulture));
    }
}

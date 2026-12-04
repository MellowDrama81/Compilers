using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Mellow.EcmaScript.Unicode;

internal static class UnicodeBoundaries
{
    internal enum Granularity { Grapheme, Word, Sentence }

    private enum Kind
    {
        Other, CR, LF, Control, Extend, ZWJ, Regional_Indicator, Prepend, SpacingMark, L, V, T, LV, LVT,
        ALetter, Hebrew_Letter, Format, MidLetter, MidNumLet, Single_Quote, Double_Quote, Numeric, MidNum,
        Katakana, ExtendNumLet, WSegSpace, Newline, ATerm, STerm, Upper, Lower, OLetter, Sep, Sp, Close, SContinue,
        Consonant, Linker, Extended_Pictographic,
    }

    private readonly record struct Range(int Start, int End, Kind Kind);
    private readonly record struct CodePoint(int Index, int Scalar, Kind Kind, Kind Indic, bool Pictographic);
    internal readonly record struct Segment(int Start, int End, bool WordLike);
    private static readonly Lazy<Dictionary<string, Range[]>> data = new(Load);

    internal static IEnumerable<Segment> Segments(string input, Granularity granularity)
    {
        if (input.Length == 0) yield break;
        List<CodePoint> points = [];
        Dictionary<string, Range[]> tables = data.Value;
        Range[] bounds = tables[granularity.ToString()];
        for (int index = 0; index < input.Length; index++)
        {
            int first = index;
            int scalar = char.IsSurrogatePair(input, index) ? char.ConvertToUtf32(input[index], input[++index]) : input[index];
            points.Add(new CodePoint(first, scalar, KindOf(bounds, scalar), KindOf(tables["Indic"], scalar),
                KindOf(tables["Pictographic"], scalar) == Kind.Extended_Pictographic));
        }
        int start = 0;
        int regional = points[0].Kind == Kind.Regional_Indicator ? 1 : 0;
        bool wordLike = granularity == Granularity.Word && IsWordLike(points[0]);
        for (int index = 1; index < points.Count; index++)
        {
            bool breaks = granularity switch
            {
                Granularity.Grapheme => GraphemeBreak(points, index, regional),
                Granularity.Word => WordBreak(points, index, regional),
                _ => SentenceBreak(points, index),
            };
            if (breaks)
            {
                yield return new Segment(start, points[index].Index, wordLike);
                start = points[index].Index;
                wordLike = false;
            }
            Kind current = points[index].Kind;
            if (current == Kind.Regional_Indicator) regional++;
            else if (!IsIgnored(current) || granularity != Granularity.Word) regional = 0;
            if (granularity == Granularity.Word) wordLike |= IsWordLike(points[index]);
        }
        yield return new Segment(start, input.Length, wordLike);
    }

    private static bool GraphemeBreak(List<CodePoint> points, int index, int regional)
    {
        Kind left = points[index - 1].Kind;
        Kind right = points[index].Kind;
        if (left == Kind.CR && right == Kind.LF) return false;
        if (left is Kind.CR or Kind.LF or Kind.Control || right is Kind.CR or Kind.LF or Kind.Control) return true;
        if (left == Kind.L && right is Kind.L or Kind.V or Kind.LV or Kind.LVT ||
            left is Kind.LV or Kind.V && right is Kind.V or Kind.T ||
            left is Kind.LVT or Kind.T && right == Kind.T) return false;
        if (right is Kind.Extend or Kind.ZWJ or Kind.SpacingMark || left == Kind.Prepend) return false;
        if (points[index].Indic == Kind.Consonant)
        {
            bool linker = false;
            int previous = index - 1;
            while (previous >= 0 && points[previous].Indic is Kind.Extend or Kind.Linker)
            {
                linker |= points[previous].Indic == Kind.Linker;
                previous--;
            }
            if (linker && previous >= 0 && points[previous].Indic == Kind.Consonant) return false;
        }
        if (left == Kind.ZWJ && points[index].Pictographic)
        {
            int previous = index - 2;
            while (previous >= 0 && points[previous].Kind == Kind.Extend) previous--;
            if (previous >= 0 && points[previous].Pictographic) return false;
        }
        return left != Kind.Regional_Indicator || right != Kind.Regional_Indicator || regional % 2 == 0;
    }

    private static bool WordBreak(List<CodePoint> points, int index, int regional)
    {
        Kind previous = points[index - 1].Kind;
        Kind right = points[index].Kind;
        if (previous == Kind.CR && right == Kind.LF) return false;
        if (Line(previous) || Line(right)) return true;
        if (previous == Kind.ZWJ && points[index].Pictographic) return false;
        if (previous == Kind.WSegSpace && right == Kind.WSegSpace) return false;
        if (IsIgnored(right)) return false;
        int prior = Before(points, index - 1);
        if (prior < 0) return true;
        Kind left = points[prior].Kind;
        int head = Before(points, prior - 1);
        Kind before = head >= 0 ? points[head].Kind : Kind.Other;
        int next = index + 1;
        while (next < points.Count && IsIgnored(points[next].Kind)) next++;
        Kind after = next < points.Count ? points[next].Kind : Kind.Other;
        if (Letter(left) && Letter(right) || left == Kind.Hebrew_Letter && right == Kind.Single_Quote) return false;
        if (Letter(left) && LetterJoiner(right) && Letter(after) ||
            Letter(before) && LetterJoiner(left) && Letter(right)) return false;
        if (left == Kind.Hebrew_Letter && right == Kind.Double_Quote && after == Kind.Hebrew_Letter ||
            before == Kind.Hebrew_Letter && left == Kind.Double_Quote && right == Kind.Hebrew_Letter) return false;
        if (left == Kind.Numeric && (right == Kind.Numeric || Letter(right)) || Letter(left) && right == Kind.Numeric) return false;
        if (left == Kind.Numeric && NumberJoiner(right) && after == Kind.Numeric ||
            before == Kind.Numeric && NumberJoiner(left) && right == Kind.Numeric) return false;
        if (left == Kind.Katakana && right == Kind.Katakana) return false;
        if ((Letter(left) || left is Kind.Numeric or Kind.Katakana or Kind.ExtendNumLet) && right == Kind.ExtendNumLet ||
            left == Kind.ExtendNumLet && (Letter(right) || right is Kind.Numeric or Kind.Katakana)) return false;
        return left != Kind.Regional_Indicator || right != Kind.Regional_Indicator || regional % 2 == 0;

        static bool Line(Kind kind) => kind is Kind.CR or Kind.LF or Kind.Newline;
        static bool Letter(Kind kind) => kind is Kind.ALetter or Kind.Hebrew_Letter;
        static bool LetterJoiner(Kind kind) => kind is Kind.MidLetter or Kind.MidNumLet or Kind.Single_Quote;
        static bool NumberJoiner(Kind kind) => kind is Kind.MidNum or Kind.MidNumLet or Kind.Single_Quote;
    }

    private static bool SentenceBreak(List<CodePoint> points, int index)
    {
        Kind previous = points[index - 1].Kind;
        Kind next = points[index].Kind;
        if (previous == Kind.CR && next == Kind.LF) return false;
        if (Paragraph(previous)) return true;
        if (IsIgnored(next)) return false;
        int prior = Before(points, index - 1);
        if (prior < 0) return false;
        Kind left = points[prior].Kind;
        if (left == Kind.ATerm)
        {
            if (next == Kind.Numeric) return false;
            int head = Before(points, prior - 1);
            if (next == Kind.Upper && head >= 0 && points[head].Kind is Kind.Upper or Kind.Lower) return false;
        }
        while (prior >= 0 && points[prior].Kind == Kind.Sp) prior = Before(points, prior - 1);
        while (prior >= 0 && points[prior].Kind == Kind.Close) prior = Before(points, prior - 1);
        if (prior < 0 || points[prior].Kind is not (Kind.ATerm or Kind.STerm)) return false;
        if (next is Kind.Close or Kind.Sp or Kind.SContinue or Kind.ATerm or Kind.STerm || Paragraph(next)) return false;
        if (points[prior].Kind == Kind.ATerm)
        {
            for (int scan = index; scan < points.Count; scan++)
            {
                Kind kind = points[scan].Kind;
                if (kind == Kind.Lower) return false;
                if (kind is Kind.Upper or Kind.OLetter or Kind.ATerm or Kind.STerm || Paragraph(kind)) break;
            }
        }
        return true;

        static bool Paragraph(Kind kind) => kind is Kind.CR or Kind.LF or Kind.Sep;
    }

    private static bool IsWordLike(CodePoint point) => point.Kind is Kind.ALetter or Kind.Hebrew_Letter or Kind.Numeric or Kind.Katakana ||
        Rune.TryCreate(point.Scalar, out Rune rune) && Rune.IsLetter(rune);

    private static bool IsIgnored(Kind kind) => kind is Kind.Extend or Kind.Format or Kind.ZWJ;

    private static int Before(List<CodePoint> points, int index)
    {
        while (index >= 0 && IsIgnored(points[index].Kind)) index--;
        return index;
    }

    private static Kind KindOf(Range[] ranges, int scalar)
    {
        int left = 0, right = ranges.Length - 1;
        while (left <= right)
        {
            int index = left + (right - left) / 2;
            Range range = ranges[index];
            if (scalar < range.Start) right = index - 1;
            else if (scalar > range.End) left = index + 1;
            else return range.Kind;
        }
        return Kind.Other;
    }

    private static Dictionary<string, Range[]> Load()
    {
        using Stream embedded = typeof(UnicodeBoundaries).Assembly.GetManifestResourceStream("Mellow.EcmaScript.Unicode.BoundaryData")
            ?? throw new InvalidOperationException("Unicode boundary data is missing");
        using GZipStream decompressed = new(embedded, CompressionMode.Decompress);
        using JsonDocument document = JsonDocument.Parse(decompressed);
        return document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.EnumerateArray()
            .Select(range => new Range(range[0].GetInt32(), range[1].GetInt32(), Enum.Parse<Kind>(range[2].GetString()!))).ToArray());
    }
}

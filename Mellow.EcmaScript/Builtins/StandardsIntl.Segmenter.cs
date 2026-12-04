using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private void AddSegmenter()
    {
        ObjectValue prototype = new(realm.ObjectPrototype);
        ObjectValue segmentsPrototype = new(realm.ObjectPrototype);
        CreateService("Segmenter", 0, prototype, (args, actualPrototype) =>
        {
            IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(Arguments.Get(args, 0));
            IValue options = Options(Arguments.Get(args, 1), coerce: false);
            TextOption(options, "localeMatcher", "lookup", "best fit");
            string granularity = TextOption(options, "granularity", "grapheme", "word", "sentence") ?? "grapheme";
            return new SegmenterValue(actualPrototype, new NegotiatedLocale(requested).Name, granularity);
        });
        Method(prototype, "resolvedOptions", 0, (receiver, _) =>
        {
            SegmenterValue segmenter = RequireSegmenter(receiver);
            return Record(("locale", Text(segmenter.Locale)), ("granularity", Text(segmenter.Granularity)));
        });
        Method(prototype, "segment", 1, (receiver, args) =>
        {
            SegmenterValue segmenter = RequireSegmenter(receiver);
            string input = Arguments.Get(args, 0).AsString();
            UnicodeBoundaries.Granularity granularity =
                Enum.Parse<UnicodeBoundaries.Granularity>(segmenter.Granularity, ignoreCase: true);
            return new SegmentsValue(segmentsPrototype, input, granularity);
        });
        Method(segmentsPrototype, "containing", 1, (receiver, args) =>
        {
            SegmentsValue segments = RequireSegments(receiver);
            double numeric = Operations.ToIntegerOrInfinity(Arguments.Get(args, 0));
            if (numeric < 0 || numeric >= segments.Input.Length) return UndefinedValue.Instance;
            UnicodeBoundaries.Segment[] items = segments.Segments.Value;
            int first = 0, last = items.Length - 1;
            while (first <= last)
            {
                int middle = first + (last - first) / 2;
                UnicodeBoundaries.Segment segment = items[middle];
                if (numeric >= segment.End) first = middle + 1;
                else if (numeric < segment.Start) last = middle - 1;
                else return RecordSegment(segments, segment);
            }
            return UndefinedValue.Instance;
        });
        NativeFunction iterator = new NativeFunction("[Symbol.iterator]", (receiver, _) =>
        {
            SegmentsValue segments = RequireSegments(receiver);
            return new IteratorValue(segments.Segments.Value.Select(segment => (IValue)RecordSegment(segments, segment)), IteratorKind.Segment);
        }).InRealm(realm);
        segmentsPrototype.DefineOwn(SymbolValue.Iterator, iterator, enumerable: false);
    }

    private static SegmenterValue RequireSegmenter(IValue receiver) => receiver as SegmenterValue ??
        throw IntlLocaleId.TypeError("Intl.Segmenter method called with an incompatible receiver");

    private static SegmentsValue RequireSegments(IValue receiver) => receiver as SegmentsValue ??
        throw IntlLocaleId.TypeError("Segments method called with an incompatible receiver");

    private static ObjectValue RecordSegment(SegmentsValue source, UnicodeBoundaries.Segment segment)
    {
        ObjectValue result = Record(("segment", Text(source.Input[segment.Start..segment.End])),
            ("index", new IntegerValue(segment.Start)), ("input", Text(source.Input)));
        if (source.Granularity == UnicodeBoundaries.Granularity.Word)
            result.DefineOwn(new StringValue("isWordLike"), BooleanValue.From(segment.WordLike));
        return result;
    }

    private sealed class SegmenterValue(IValue prototype, string locale, string granularity) : ObjectValue(prototype)
    {
        internal string Locale { get; } = locale;
        internal string Granularity { get; } = granularity;
    }

    private sealed class SegmentsValue(IValue prototype, string input, UnicodeBoundaries.Granularity granularity) : ObjectValue(prototype)
    {
        internal string Input { get; } = input;
        internal UnicodeBoundaries.Granularity Granularity { get; } = granularity;
        internal Lazy<UnicodeBoundaries.Segment[]> Segments { get; } = new(() => UnicodeBoundaries.Segments(input, granularity).ToArray());
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Unicode;

internal sealed class IanaTimeZones
{
    private static readonly Lazy<ZipArchive> archive = new(() =>
        new ZipArchive(typeof(IanaTimeZones).Assembly.GetManifestResourceStream("Mellow.EcmaScript.Unicode.TimeZoneData")
            ?? throw new InvalidOperationException("IANA time-zone data is missing")));
    private static readonly ConcurrentDictionary<string, IanaTimeZones?> loaded = new(StringComparer.Ordinal);
    private readonly long[] transitions;
    private readonly int[] indices;
    private readonly ZoneOffset[] offsets;
    private readonly RecurrentOffset? future;

    internal static IanaTimeZones? Find(string id) => loaded.GetOrAdd(id, Load);

    private IanaTimeZones(JsonElement data)
    {
        transitions = data[0].Deserialize<long[]>()!;
        indices = data[1].Deserialize<int[]>()!;
        offsets = data[2].EnumerateArray()
            .Select(item => new ZoneOffset(TimeSpan.FromSeconds(item[0].GetInt32()), item[1].GetInt32() != 0)).ToArray();
        if (data[3].GetString() is { Length: > 0 } rules) future = RecurrentOffset.Parse(rules);
    }

    private static IanaTimeZones? Load(string id)
    {
        ZipArchive zones = archive.Value;
        lock (zones)
        {
            ZipArchiveEntry? entry = zones.GetEntry(id);
            if (entry is null) return null;
            using Stream file = entry.Open();
            using JsonDocument document = JsonDocument.Parse(file);
            return new IanaTimeZones(document.RootElement);
        }
    }

    internal ZoneOffset At(double milliseconds)
    {
        long second = (long)Math.Floor(milliseconds / 1000);
        if (future is not null && (transitions.Length == 0 || second >= transitions[^1])) return future.At(milliseconds);
        int position = Array.BinarySearch(transitions, second);
        if (position < 0) position = ~position - 1;
        return offsets[position < 0 ? 0 : indices[position]];
    }

    internal readonly record struct ZoneOffset(TimeSpan Offset, bool IsDaylight);

    private sealed record RecurrentOffset(ZoneOffset Standard, ZoneOffset? Daylight, Transition? Start, Transition? End)
    {
        private const string name = @"(?:[A-Za-z]+|<[^>]+>)";
        private const string offset = @"[+-]?[0-9]+(?::[0-9]{2}(?::[0-9]{2})?)?";
        private static readonly Regex rule = new($"\\A{name}(?<standard>{offset})(?:{name}(?<daylight>{offset})?,(?<start>[^,]+),(?<end>[^,]+))?\\z",
            RegexOptions.CultureInvariant);

        internal static RecurrentOffset Parse(string text)
        {
            Match match = rule.Match(text);
            if (!match.Success) throw new InvalidDataException($"Invalid recurring time-zone rules '{text}'");
            TimeSpan standard = TimeSpan.FromSeconds(-Seconds(match.Groups["standard"].Value));
            if (!match.Groups["start"].Success) return new(new(standard, false), null, null, null);
            TimeSpan daylight = match.Groups["daylight"].Success
                ? TimeSpan.FromSeconds(-Seconds(match.Groups["daylight"].Value)) : standard + TimeSpan.FromHours(1);
            return new(new(standard, false), new(daylight, true),
                Transition.Parse(match.Groups["start"].Value), Transition.Parse(match.Groups["end"].Value));
        }

        internal ZoneOffset At(double time)
        {
            if (Daylight is not ZoneOffset daylight) return Standard;
            long year = DateValue.Components(time + Standard.Offset.TotalMilliseconds).Year;
            double start = Start!.InYear(year, Standard.Offset, Standard.Offset);
            double end = End!.InYear(year, Standard.Offset, daylight.Offset);
            return (start <= end ? time >= start && time < end : time >= start || time < end) ? daylight : Standard;
        }

        internal static int Seconds(string value)
        {
            string[] parts = value.TrimStart('+', '-').Split(':');
            int seconds = Read(parts[0]) * 3600 + (parts.Length > 1 ? Read(parts[1]) * 60 : 0) +
                (parts.Length > 2 ? Read(parts[2]) : 0);
            return value.StartsWith('-') ? -seconds : seconds;
        }
    }

    private sealed record Transition(char Kind, int Day, int Month, int Week, int Seconds, char Frame)
    {
        internal static Transition Parse(string rule)
        {
            string[] parts = rule.Split('/', 2);
            string date = parts[0];
            string time = parts.Length == 2 ? parts[1] : "2";
            char frame = char.IsAsciiLetter(time[^1]) ? time[^1] : 'w';
            if (char.IsAsciiLetter(time[^1])) time = time[..^1];
            int seconds = RecurrentOffset.Seconds(time);
            if (date.StartsWith('M'))
            {
                string[] fields = date[1..].Split('.');
                return new('M', Read(fields[2]), Read(fields[0]), Read(fields[1]), seconds, frame);
            }
            return date.StartsWith('J') ? new('J', Read(date[1..]), 0, 0, seconds, frame) :
                new('0', Read(date), 0, 0, seconds, frame);
        }

        internal double InYear(long year, TimeSpan standard, TimeSpan previous)
        {
            double day;
            if (Kind == 'M')
            {
                double start = DateValue.MakeTime(year, Month - 1, 1, 0, 0, 0, 0);
                int weekday = DateValue.Components(start).Weekday;
                day = start + ((Day + 7 - weekday) % 7 + 7 * (Week - 1)) * DateValue.MsPerDay;
                if (Week == 5 && DateValue.Components(day).Month != Month - 1) day -= 7 * DateValue.MsPerDay;
            }
            else
            {
                bool leap = year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
                int ordinal = Kind == 'J' ? Day - 1 + (leap && Day >= 60 ? 1 : 0) : Day;
                day = DateValue.MakeTime(year, 0, ordinal + 1, 0, 0, 0, 0);
            }
            double offset = Frame == 's' ? standard.TotalMilliseconds : Frame == 'w' ? previous.TotalMilliseconds : 0;
            return day + Seconds * 1000d - offset;
        }
    }

    private static int Read(string value) => int.Parse(value, CultureInfo.InvariantCulture);
}

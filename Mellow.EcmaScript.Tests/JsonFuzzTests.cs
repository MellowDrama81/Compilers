using System.Text.Json;
using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Tests
{
    /// <summary>
    /// Random nested values survive <c>JSON.stringify</c> then <c>JSON.parse</c>, the text is valid JSON to .NET's own
    /// parser, and stringifying again gives the same text. Seeds are fixed, so any failure is reproducible.
    /// </summary>
    public class JsonFuzzTests
    {
        private sealed class Generator
        {
            private readonly Random random;
            public Generator(int seed) => random = new Random(seed);

            public IValue Value(int depth)
            {
                int choice = random.Next(depth == 0 ? 6 : 8);
                return choice switch
                {
                    0 => new IntegerValue(random.NextInt64(-1_000_000_000_000_000, 1_000_000_000_000_000)),
                    1 => new NumberValue(Number()),
                    2 => new StringValue(Text()),
                    3 => BooleanValue.From(random.Next(2) == 0),
                    4 => NullValue.Instance,
                    5 => new IntegerValue(random.Next(-5, 6)),
                    6 => new ListValue(Enumerable.Range(0, random.Next(5)).Select(_ => Value(depth - 1)).ToArray()),
                    _ => Object(depth),
                };
            }

            private IValue Object(int depth)
            {
                ObjectValue result = new ObjectValue(UndefinedValue.Instance);
                for (int i = random.Next(5); i > 0; i--)
                {
                    IValue value = Value(depth - 1);
                    // null is kept, but undefined would delete the property, so it's never generated.
                    result[new StringValue(Text())] = value;
                }
                return result;
            }

            /// <summary>Any finite double: random bit patterns cover tiny, huge, subnormal and long-digit values.</summary>
            private double Number()
            {
                while (true)
                {
                    double value = random.Next(3) == 0
                        ? Math.Round(random.NextDouble() * 1000 - 500, random.Next(6))
                        : BitConverter.Int64BitsToDouble(random.NextInt64());
                    if (double.IsFinite(value)) return value;
                }
            }

            /// <summary>Text with the characters JSON must escape, plus letters, emoji (surrogate pairs) and spaces.</summary>
            private string Text()
            {
                string[] pieces = { "a", "Z", "é", "日本", "😀", " ", "\"", "\\", "/", "\n", "\t", "\r", "\b", "\f", "\u0000", "\u001f", "\u007f", ((char)0x2028).ToString(), "x" };
                return string.Concat(Enumerable.Range(0, random.Next(6)).Select(_ => pieces[random.Next(pieces.Length)]));
            }
        }

        /// <summary>Equal as JSON values: numbers by value (an integral number may come back as an integer), objects in order.</summary>
        private static bool JsonEquals(IValue left, IValue right) => (left, right) switch
        {
            (IntegerValue or NumberValue, IntegerValue or NumberValue) => left is IntegerValue a && right is IntegerValue b
                ? a.Value == b.Value
                : left.AsDoubleForTest() == right.AsDoubleForTest(),
            (StringValue a, StringValue b) => a.Value == b.Value,
            (BooleanValue a, BooleanValue b) => a.Value == b.Value,
            (NullValue, NullValue) => true,
            (ListValue a, ListValue b) => a.ToJsonItems().Count == b.ToJsonItems().Count
                && a.ToJsonItems().Zip(b.ToJsonItems()).All(pair => JsonEquals(pair.First, pair.Second)),
            (ObjectValue a, ObjectValue b) => a.ToJsonProperties().Count == b.ToJsonProperties().Count
                && a.ToJsonProperties().Zip(b.ToJsonProperties()).All(pair =>
                    pair.First.Key.Equals(pair.Second.Key) && JsonEquals(pair.First.Value, pair.Second.Value)),
            _ => false,
        };

        [Fact]
        public void RandomValuesSurviveARoundTrip()
        {
            var failures = new List<string>();
            for (int seed = 1; seed <= 300; seed++)
            {
                IValue original = new Generator(seed).Value(4);
                string? failure = Check(seed, original, UndefinedValue.Instance) ?? Check(seed, original, new IntegerValue(2));
                if (failure is not null) failures.Add(failure);
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures.Take(5)));
        }

        private static string? Check(int seed, IValue original, IValue space)
        {
            string text = ((StringValue)Json.Stringify(original, UndefinedValue.Instance, space)).Value;

            // Valid JSON to an independent parser.
            try { using JsonDocument _ = JsonDocument.Parse(text); }
            catch (JsonException exception) { return $"seed {seed}: invalid JSON ({exception.Message}): {text}"; }

            IValue parsed = Json.Parse(text);
            if (!JsonEquals(original, parsed)) return $"seed {seed}: round trip changed the value: {text} -> {parsed}";

            string again = ((StringValue)Json.Stringify(parsed, UndefinedValue.Instance, space)).Value;
            if (again != text) return $"seed {seed}: stringify isn't stable:\n{text}\n{again}";
            return null;
        }

        [Fact]
        public void NumbersRoundTripExactly()
        {
            // Every finite double, written as JavaScript would write it, must read back as exactly the same double.
            Random random = new Random(1234);
            for (int i = 0; i < 20000; i++)
            {
                double value = BitConverter.Int64BitsToDouble(random.NextInt64());
                if (!double.IsFinite(value)) continue;
                string text = NumberValue.Format(value);
                Assert.True(double.Parse(text, System.Globalization.CultureInfo.InvariantCulture) == value, $"{value:R} was written as {text}");
            }
        }
    }

    internal static class JsonTestExtensions
    {
        public static double AsDoubleForTest(this IValue value) => value is IntegerValue integer ? integer.Value : ((NumberValue)value).Value;

        public static IReadOnlyList<IValue> ToJsonItems(this ListValue list) =>
            Enumerable.Range(0, (int)((IntegerValue)list[new StringValue("length")]).Value).Select(i => list[new IntegerValue(i)]).ToArray();

        public static IReadOnlyList<KeyValuePair<IValue, IValue>> ToJsonProperties(this ObjectValue value) =>
            ((ListValue)Interpreter.Evaluate("Object.entries(o)", ContextWith(value))).ToJsonItems()
                .Select(entry => new KeyValuePair<IValue, IValue>(entry[new IntegerValue(0)], entry[new IntegerValue(1)])).ToArray();

        private static Context ContextWith(IValue value)
        {
            Context context = new Context();
            context.Add("o", value);
            return context;
        }
    }
}

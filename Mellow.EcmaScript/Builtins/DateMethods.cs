using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// The <c>Date</c> global and the methods on dates, following JavaScript. Local-time methods use the host's time
    /// zone; the <c>UTC</c> ones don't depend on it.
    /// </summary>
    public static class DateMethods
    {
        // Calendar fields in the order the setters take them.
        private enum Field { Year, Month, Day, Hours, Minutes, Seconds, Milliseconds }

        private static readonly Dictionary<string, NativeFunction> methods = BuildMethods().ToDictionary(method => method.Name);

        /// <summary>The built-in method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> Names => methods.Keys;

        /// <summary>
        /// <c>Date()</c> is now; <c>Date(milliseconds)</c>, <c>Date(text)</c> or <c>Date(otherDate)</c> a given time;
        /// <c>Date(year, monthIndex, day?, hours?, minutes?, seconds?, ms?)</c> a local date (years 0-99 mean 1900-1999).
        /// In standards mode, calling <c>Date</c> as a function returns the current time as a string.
        /// </summary>
        internal static NativeFunction Constructor { get; } = new DateConstructor();

        private static DateValue CreateDate(IReadOnlyList<IValue> args)
        {
            if (args.Count == 0) return DateValue.Now();
            if (args.Count == 1)
            {
                return args[0] switch
                {
                    DateValue other => new DateValue(other.Time),
                    StringValue text => new DateValue(DateValue.Parse(text.Value)),
                    _ => new DateValue(Number(args[0])),
                };
            }
            return new DateValue(DateValue.FromLocal(FromComponents(args)));
        }

        private sealed class DateConstructor : NativeFunction, IConstructor
        {
            public DateConstructor() : base("Date", (_, args) =>
                Realm.Current.IsStandards ? new StringValue(DateValue.Now().ToString()) : CreateDate(args),
                new[]
                {
                    Member("now", args => new IntegerValue(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())),
                    Member("parse", args => TimeResult(DateValue.Parse(Arguments.Text(args, 0, "")))),
                    Member("UTC", args => TimeResult(DateValue.TimeClip(FromComponents(args)))),
                })
            {
                PrototypeObject = () => Realm.Current.DatePrototype;
                InstanceTest = value => value is DateValue;
                Arity = 7;
            }

            public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
            {
                DateValue result = CreateDate(arguments);
                if (Realm.Current.IsStandards && newTarget[new StringValue("prototype")] is IValue prototype &&
                    PropertyAccess.IsObject(prototype)) result.OwnPropertyStore.Prototype = prototype;
                return result;
            }
        }

        private static IEnumerable<NativeFunction> BuildMethods()
        {
            yield return Method("getTime", date => date.TimeValue);
            yield return Method("valueOf", date => date.TimeValue);
            yield return Method("getTimezoneOffset", date => date.IsValid ? new IntegerValue((long)(-DateValue.LocalOffset(date.Time) / 60000)) : NaN);

            foreach (bool utc in new[] { false, true })
            {
                string prefix = utc ? "getUTC" : "get";
                yield return Getter(prefix + "FullYear", utc, c => c.Year);
                yield return Getter(prefix + "Month", utc, c => c.Month);
                yield return Getter(prefix + "Date", utc, c => c.Day);
                yield return Getter(prefix + "Day", utc, c => c.Weekday);
                yield return Getter(prefix + "Hours", utc, c => c.Hours);
                yield return Getter(prefix + "Minutes", utc, c => c.Minutes);
                yield return Getter(prefix + "Seconds", utc, c => c.Seconds);
                yield return Getter(prefix + "Milliseconds", utc, c => c.Milliseconds);

                string set = utc ? "setUTC" : "set";
                yield return Setter(set + "FullYear", utc, Field.Year, 3);
                yield return Setter(set + "Month", utc, Field.Month, 2);
                yield return Setter(set + "Date", utc, Field.Day, 1);
                yield return Setter(set + "Hours", utc, Field.Hours, 4);
                yield return Setter(set + "Minutes", utc, Field.Minutes, 3);
                yield return Setter(set + "Seconds", utc, Field.Seconds, 2);
                yield return Setter(set + "Milliseconds", utc, Field.Milliseconds, 1);
            }

            yield return new NativeFunction("setTime", (thisValue, args) =>
            {
                DateValue date = This(thisValue, "setTime");
                date.Time = DateValue.TimeClip(Number(Arguments.Get(args, 0)));
                return date.TimeValue;
            });

            yield return Method("toISOString", date =>
                date.IsValid ? new StringValue(DateValue.FormatIso(date.Time)) : throw new Exception("Invalid time value"));
            yield return Method("toJSON", date => date.IsValid ? new StringValue(DateValue.FormatIso(date.Time)) : NullValue.Instance);
            yield return Method("toString", date => new StringValue(date.ToString()));
            yield return Method("toDateString", date => new StringValue(date.IsValid ? DateValue.FormatDate(DateValue.ToLocal(date.Time)) : "Invalid Date"));
            yield return Method("toTimeString", date => new StringValue(date.IsValid ? DateValue.FormatTime(date.Time) : "Invalid Date"));
            yield return Method("toUTCString", date => new StringValue(date.IsValid ? DateValue.FormatUtc(date.Time) : "Invalid Date"));
            // These format with a .NET culture: the host's current culture, or a culture name such as "en-US".
            yield return LocaleMethod("toLocaleString", "G");
            yield return LocaleMethod("toLocaleDateString", "d");
            yield return LocaleMethod("toLocaleTimeString", "T");
        }

        private static IValue NaN => new NumberValue(double.NaN);

        private static IValue TimeResult(double time) => double.IsNaN(time) ? NaN : new IntegerValue((long)time);

        /// <summary>Like ToNumber for the Date constructor: missing arguments and text that isn't a number are NaN.</summary>
        private static double Number(IValue value) => value switch
        {
            UndefinedValue => double.NaN,
            DateValue date => date.Time,
            StringValue text => double.TryParse(text.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed) ? parsed : double.NaN,
            _ => value.AsDouble(),
        };

        /// <summary>A time value (in whichever frame) from (year, month, day?, hours?, minutes?, seconds?, ms?); years 0-99 mean 1900-1999.</summary>
        private static double FromComponents(IReadOnlyList<IValue> args)
        {
            double year = Number(Arguments.Get(args, 0));
            if (double.IsFinite(year) && Math.Truncate(year) is >= 0 and <= 99) year = 1900 + Math.Truncate(year);
            double Part(int index, double defaultValue) => index < args.Count ? Number(args[index]) : defaultValue;
            return DateValue.MakeTime(year, Part(1, 0), Part(2, 1), Part(3, 0), Part(4, 0), Part(5, 0), Part(6, 0));
        }

        private static NativeFunction Getter(string name, bool utc, Func<(long Year, int Month, int Day, int Hours, int Minutes, int Seconds, int Milliseconds, int Weekday), long> field) =>
            Method(name, date => date.IsValid
                ? new IntegerValue(field(DateValue.Components(utc ? date.Time : DateValue.ToLocal(date.Time))))
                : NaN);

        /// <summary>
        /// A setter for <paramref name="first"/> and up to <paramref name="count"/> following fields
        /// (<c>setHours(h, m?, s?, ms?)</c>). Values out of range roll over, as in JavaScript.
        /// </summary>
        private static NativeFunction Setter(string name, bool utc, Field first, int count) =>
            new NativeFunction(name, (thisValue, args) =>
            {
                DateValue date = This(thisValue, name);

                // Setting the year of an invalid date starts from time 0; any other field leaves it invalid.
                double frameTime = date.IsValid ? (utc ? date.Time : DateValue.ToLocal(date.Time)) : (first == Field.Year ? 0 : double.NaN);
                if (double.IsNaN(frameTime)) return NaN;

                var c = DateValue.Components(frameTime);
                double[] fields = { c.Year, c.Month, c.Day, c.Hours, c.Minutes, c.Seconds, c.Milliseconds };
                for (int i = 0; i < count && i < Math.Max(1, args.Count); i++)
                    fields[(int)first + i] = Number(Arguments.Get(args, i));

                double time = DateValue.MakeTime(fields[0], fields[1], fields[2], fields[3], fields[4], fields[5], fields[6]);
                date.Time = DateValue.TimeClip(utc ? time : DateValue.FromLocal(time));
                return date.TimeValue;
            });

        private static NativeFunction LocaleMethod(string name, string format) =>
            new NativeFunction(name, (thisValue, args) =>
            {
                DateValue date = This(thisValue, name);
                if (Realm.Current.IsStandards)
                    return StandardsIntl.DateToLocaleString(date, Arguments.Get(args, 0), Arguments.Get(args, 1), format);
                string? locale = Arguments.IsMissing(args, 0) ? null : Arguments.Get(args, 0).AsString();
                return new StringValue(date.IsValid ? DateValue.FormatLocale(date.Time, format, locale) : "Invalid Date");
            });

        private static NativeFunction Method(string name, Func<DateValue, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(This(thisValue, name)));

        private static KeyValuePair<string, IValue> Member(string name, Func<IReadOnlyList<IValue>, IValue> implementation) =>
            new KeyValuePair<string, IValue>(name, new NativeFunction(name, (thisValue, args) => implementation(args)));

        private static DateValue This(IValue thisValue, string name) =>
            thisValue as DateValue ?? throw new Exception($"{name} called on something that isn't a date");
    }
}

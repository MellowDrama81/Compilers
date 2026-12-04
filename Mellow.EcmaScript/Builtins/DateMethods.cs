using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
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

        internal static NativeFunction CreateConstructor(Realm realm) => new DateConstructor(realm);

        internal static void InitializePrototype(Realm realm, NativeFunction constructor)
        {
            ObjectValue prototype = realm.DatePrototype;
            foreach (NativeFunction method in methods.Values)
                prototype.DefineOwn(new StringValue(method.Name), method.InRealm(realm), enumerable: false);
            prototype.DefineOwn(new StringValue("constructor"), constructor, enumerable: false);
            prototype.DefineOwn(new StringValue("toGMTString"), prototype[new StringValue("toUTCString")], enumerable: false);
            NativeFunction primitive = new("[Symbol.toPrimitive]", (receiver, args) =>
            {
                if (!PropertyAccess.IsObject(receiver)) throw EnvironmentRecord.Error("TypeError", "Expected an object");
                IValue hint = Arguments.Get(args, 0);
                PrimitiveHint preferred = hint switch
                {
                    StringValue { Value: "default" or "string" } => PrimitiveHint.String,
                    StringValue { Value: "number" } => PrimitiveHint.Number,
                    _ => throw EnvironmentRecord.Error("TypeError", "Invalid Date primitive hint"),
                };
                return Conversions.OrdinaryToPrimitive(receiver, preferred);
            }) { Arity = 1 };
            prototype.DefineDataProperty(SymbolValue.ToPrimitive, primitive.InRealm(realm), false, false, true);
        }

        private static DateValue CreateDate(IReadOnlyList<IValue> args)
        {
            if (args.Count == 0) return DateValue.Now();
            if (args.Count == 1)
            {
                if (Realm.Current.IsStandards)
                {
                    if (args[0] is DateValue date) return new DateValue(date.Time);
                    IValue value = Conversions.ToPrimitive(args[0], PrimitiveHint.Default);
                    return new DateValue(value is StringValue or CharacterValue ? DateValue.Parse(value.AsString()) : Number(value));
                }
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
            public DateConstructor(Realm? realm = null) : base("Date", (_, args) => realm is null ? CreateDate(args) :
                new StringValue(DateValue.Now().ToString()),
                new[]
                {
                    Member(realm, "now", 0, _ => new IntegerValue(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())),
                    Member(realm, "parse", 1, args => TimeResult(DateValue.Parse(Arguments.Get(args, 0).AsString()))),
                    Member(realm, "UTC", 7, args => TimeResult(DateValue.TimeClip(FromComponents(args)))),
                })
            {
                FunctionRealm = realm;
                PrototypeObject = () => (realm ?? Realm.Current).DatePrototype;
                InstanceTest = value => value is DateValue;
                Arity = 7;
            }

            public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
            {
                using IDisposable? scope = FunctionRealm?.Enter();
                DateValue result = CreateDate(arguments);
                if (Realm.Current.IsStandards)
                {
                    IValue prototype = PropertyAccess.Get(newTarget, new StringValue("prototype"), newTarget);
                    result.OwnPropertyStore.Prototype = PropertyAccess.IsObject(prototype) ? prototype : CallOperations.RealmOf(newTarget).DatePrototype;
                }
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
            }) { Arity = 1 };

            yield return Method("toISOString", date =>
                date.IsValid ? new StringValue(DateValue.FormatIso(date.Time)) : throw (Realm.Current.IsStandards
                    ? EnvironmentRecord.Error("RangeError", "Invalid time value") : new Exception("Invalid time value")));
            yield return new NativeFunction("toJSON", (receiver, _) =>
            {
                if (!Realm.Current.IsStandards)
                {
                    DateValue date = This(receiver, "toJSON");
                    return date.IsValid ? new StringValue(DateValue.FormatIso(date.Time)) : NullValue.Instance;
                }
                IValue target = Conversions.ToObject(receiver);
                IValue primitive = Conversions.ToPrimitive(target, PrimitiveHint.Number);
                if (primitive is NumberValue number && !double.IsFinite(number.Value)) return NullValue.Instance;
                if (PropertyAccess.Get(target, new StringValue("toISOString"), target) is not IFunction format)
                    throw EnvironmentRecord.Error("TypeError", "toISOString is not callable");
                return format.Call(target, []);
            }) { Arity = 1 };
            yield return Method("toString", date => new StringValue(date.ToString()));
            yield return Method("toDateString", date => new StringValue(date.IsValid ? DateValue.FormatDate(DateValue.ToLocal(date.Time)) : "Invalid Date"));
            yield return Method("toTimeString", date => new StringValue(date.IsValid ? DateValue.FormatTime(date.Time) : "Invalid Date"));
            yield return Method("toUTCString", date => new StringValue(date.IsValid ? DateValue.FormatUtc(date.Time) : "Invalid Date"));
            // These format with a .NET culture: the host's current culture, or a culture name such as "en-US".
            yield return LocaleMethod("toLocaleString", "G");
            yield return LocaleMethod("toLocaleDateString", "d");
            yield return LocaleMethod("toLocaleTimeString", "T");
            yield return Getter("getYear", false, date => date.Year - 1900);
            yield return new NativeFunction("setYear", (receiver, args) =>
            {
                DateValue date = This(receiver, "setYear");
                double year = AdjustLegacyYear(Number(Arguments.Get(args, 0)));
                var frame = DateValue.Components(date.IsValid ? DateValue.ToLocal(date.Time) : 0);
                double local = DateValue.MakeTime(year, frame.Month, frame.Day, frame.Hours, frame.Minutes, frame.Seconds, frame.Milliseconds);
                date.Time = DateValue.TimeClip(DateValue.FromLocal(local));
                return date.TimeValue;
            }) { Arity = 1 };
        }

        private static IValue NaN => new NumberValue(double.NaN);

        private static IValue TimeResult(double time) => double.IsNaN(time) ? NaN : new IntegerValue((long)time);

        /// <summary>Like ToNumber for the Date constructor: missing arguments and text that isn't a number are NaN.</summary>
        private static double Number(IValue value) => Realm.Current.IsStandards ? Operations.ToArithmetic(value).AsDouble() : value switch
        {
            UndefinedValue => double.NaN,
            DateValue date => date.Time,
            StringValue text => double.TryParse(text.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed) ? parsed : double.NaN,
            _ => value.AsDouble(),
        };

        /// <summary>A time value (in whichever frame) from (year, month, day?, hours?, minutes?, seconds?, ms?); years 0-99 mean 1900-1999.</summary>
        private static double FromComponents(IReadOnlyList<IValue> args)
        {
            double year = AdjustLegacyYear(Number(Arguments.Get(args, 0)));
            double Part(int index, double defaultValue) => index < args.Count ? Number(args[index]) : defaultValue;
            return DateValue.MakeTime(year, Part(1, 0), Part(2, 1), Part(3, 0), Part(4, 0), Part(5, 0), Part(6, 0));
        }

        private static double AdjustLegacyYear(double year) =>
            Math.Truncate(year) is >= 0 and <= 99 ? 1900 + Math.Truncate(year) : year;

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
                if (!Realm.Current.IsStandards && double.IsNaN(frameTime)) return NaN;
                double[] replacement = new double[Math.Min(count, Math.Max(1, args.Count))];
                for (int i = 0; i < replacement.Length; i++) replacement[i] = Number(Arguments.Get(args, i));
                if (double.IsNaN(frameTime)) return NaN;
                var c = DateValue.Components(frameTime);
                double[] fields = { c.Year, c.Month, c.Day, c.Hours, c.Minutes, c.Seconds, c.Milliseconds };
                replacement.CopyTo(fields, (int)first);

                double time = DateValue.MakeTime(fields[0], fields[1], fields[2], fields[3], fields[4], fields[5], fields[6]);
                date.Time = DateValue.TimeClip(utc ? time : DateValue.FromLocal(time));
                return date.TimeValue;
            }) { Arity = count };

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

        private static KeyValuePair<string, IValue> Member(Realm? realm, string name, int arity, Func<IReadOnlyList<IValue>, IValue> implementation)
        {
            NativeFunction method = new(name, (_, args) => implementation(args)) { Arity = arity };
            return new(name, realm is null ? method : method.InRealm(realm));
        }

        private static DateValue This(IValue thisValue, string name)
        {
            if (thisValue is DateValue date) return date;
            string message = $"{name} called on something that isn't a date";
            if (Realm.Current.IsStandards) throw new ScriptException(new ErrorValue("TypeError", message));
            throw new Exception(message);
        }
    }
}

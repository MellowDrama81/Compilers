using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// A subset of <c>Intl</c>: <c>NumberFormat</c>, <c>DateTimeFormat</c> and <c>Collator</c>, which format numbers
    /// and dates and compare text by a locale's conventions, using .NET's cultures. The locale defaults to
    /// <c>en-US</c> (not the host's), so results don't change from machine to machine. Each takes the common
    /// options; see the README for which.
    /// </summary>
    internal static class IntlMethods
    {
        public const string DefaultLocale = "en-US";

        public static ObjectValue Create()
        {
            ObjectValue intl = new ObjectValue(NullValue.Instance);
            intl.DefineOwn(new StringValue("NumberFormat"), NumberFormatConstructor, enumerable: false);
            intl.DefineOwn(new StringValue("DateTimeFormat"), DateTimeFormatConstructor, enumerable: false);
            intl.DefineOwn(new StringValue("Collator"), CollatorConstructor, enumerable: false);
            intl.DefineOwn(new StringValue("getCanonicalLocales"), new NativeFunction("getCanonicalLocales", (thisValue, args) =>
                new ListValue(Locales(Arguments.Get(args, 0)).Select(culture => (IValue)new StringValue(culture.Name)).ToList())), enumerable: false);
            intl.DefineOwn(SymbolValue.ToStringTag, new StringValue("Intl"), enumerable: false);
            return intl;
        }

        #region Options

        private static ScriptException RangeError(string message) => new ScriptException(new ErrorValue("RangeError", message));

        /// <summary>The cultures a <c>locales</c> argument names: one tag, or a list of them.</summary>
        private static List<CultureInfo> Locales(IValue locales)
        {
            IEnumerable<IValue> tags = locales switch
            {
                UndefinedValue => Array.Empty<IValue>(),
                StringValue or CharacterValue => new[] { locales },
                _ => Iteration.Values(locales, ValueFormatter.FormatNested(locales)),
            };
            List<CultureInfo> cultures = new List<CultureInfo>();
            foreach (IValue tag in tags)
            {
                string name = tag.AsString();
                try
                {
                    if (name.Length == 0) throw new CultureNotFoundException();
                    cultures.Add(CultureInfo.GetCultureInfo(name, predefinedOnly: true));
                }
                catch (CultureNotFoundException)
                {
                    throw RangeError($"Incorrect locale information provided: {name}");
                }
            }
            return cultures;
        }

        private static CultureInfo Locale(IValue locales) => Locales(locales).FirstOrDefault() ?? CultureInfo.GetCultureInfo(DefaultLocale);

        private static IValue Option(IValue options, string name) => Operations.IsNullish(options) ? UndefinedValue.Instance : options[new StringValue(name)];

        private static string? Text(IValue options, string name, params string[] allowed)
        {
            IValue value = Option(options, name);
            if (value is UndefinedValue) return null;
            string text = value.AsString();
            if (allowed.Length > 0 && !allowed.Contains(text)) throw RangeError($"Value {text} out of range for Intl options property {name}");
            return text;
        }

        private static int? Number(IValue options, string name, int minimum, int maximum)
        {
            IValue value = Option(options, name);
            if (value is UndefinedValue) return null;
            double number = Operations.ToArithmetic(value).AsDouble();
            if (double.IsNaN(number) || number < minimum || number > maximum) throw RangeError($"{name} value is out of range.");
            return (int)Math.Floor(number);
        }

        private static bool? Flag(IValue options, string name)
        {
            IValue value = Option(options, name);
            return value is UndefinedValue ? null : value.AsBool();
        }

        /// <summary>An instance: a plain object with its methods as own properties, tagged with its kind.</summary>
        private sealed class IntlObject : ObjectValue
        {
            public IntlObject(string kind, ObjectValue resolved) : base(Realm.Current.ObjectPrototype)
            {
                Kind = kind;
                DefineOwn(SymbolValue.ToStringTag, new StringValue("Intl." + kind), enumerable: false);
                DefineOwn(new StringValue("resolvedOptions"), new NativeFunction("resolvedOptions", (thisValue, args) =>
                {
                    ObjectValue copy = Realm.NewObject();
                    foreach (KeyValuePair<IValue, IValue> property in resolved.OwnProperties) copy.DefineOwn(property.Key, property.Value);
                    return copy;
                }), enumerable: false);
            }

            public string Kind { get; }

            public void Method(string name, Func<IReadOnlyList<IValue>, IValue> implementation) =>
                DefineOwn(new StringValue(name), new NativeFunction(name, (thisValue, args) => implementation(args)), enumerable: false);
        }

        private static ObjectValue Resolved(params (string Name, object? Value)[] options)
        {
            ObjectValue resolved = Realm.NewObject();
            foreach ((string name, object? value) in options)
            {
                if (value is null) continue;
                resolved.DefineOwn(new StringValue(name), value switch
                {
                    string text => new StringValue(text),
                    int number => new IntegerValue(number),
                    bool flag => BooleanValue.From(flag),
                    _ => throw new InvalidOperationException(),
                });
            }
            return resolved;
        }

        #endregion

        #region NumberFormat

        /// <summary>How a <c>NumberFormat</c> formats.</summary>
        internal sealed record NumberOptions(CultureInfo Culture, string Style, string? Currency, int MinimumIntegerDigits,
            int MinimumFractionDigits, int MaximumFractionDigits, bool UseGrouping);

        internal static NumberOptions ReadNumberOptions(IValue locales, IValue options)
        {
            CultureInfo culture = Locale(locales);
            string style = Text(options, "style", "decimal", "percent", "currency") ?? "decimal";
            string? currency = Text(options, "currency")?.ToUpperInvariant();
            if (style == "currency" && currency is null) throw new ScriptException(new ErrorValue("TypeError", "Currency code is required with currency style."));
            if (currency is not null && (currency.Length != 3 || !currency.All(char.IsAsciiLetter))) throw RangeError($"Invalid currency code : {currency}");

            int currencyDigits = currency is "JPY" or "KRW" or "VND" or "CLP" or "ISK" ? 0 : 2;
            int defaultMinimum = style == "currency" ? currencyDigits : 0;
            int defaultMaximum = style == "currency" ? currencyDigits : style == "percent" ? 0 : 3;
            int? minimum = Number(options, "minimumFractionDigits", 0, 100);
            int? maximum = Number(options, "maximumFractionDigits", 0, 100);
            int minimumFraction = minimum ?? Math.Min(defaultMinimum, maximum ?? defaultMinimum);
            int maximumFraction = maximum ?? Math.Max(minimumFraction, defaultMaximum);
            if (minimumFraction > maximumFraction) throw RangeError("maximumFractionDigits value is out of range.");

            return new NumberOptions(culture, style, currency, Number(options, "minimumIntegerDigits", 1, 21) ?? 1,
                minimumFraction, maximumFraction, Flag(options, "useGrouping") ?? true);
        }

        private static NativeFunction NumberFormatConstructor { get; } = new NativeFunction("NumberFormat", (thisValue, args) =>
        {
            NumberOptions options = ReadNumberOptions(Arguments.Get(args, 0), Arguments.Get(args, 1));
            IntlObject format = new IntlObject("NumberFormat", Resolved(
                ("locale", options.Culture.Name), ("numberingSystem", "latn"), ("style", options.Style), ("currency", options.Currency),
                ("minimumIntegerDigits", options.MinimumIntegerDigits), ("minimumFractionDigits", options.MinimumFractionDigits),
                ("maximumFractionDigits", options.MaximumFractionDigits), ("useGrouping", options.UseGrouping)));
            format.Method("format", formatArgs => new StringValue(FormatNumber(Arguments.Get(formatArgs, 0), options)));
            return format;
        }, new[] { SupportedLocalesOf() }) { InstanceTest = value => value is IntlObject { Kind: "NumberFormat" } };

        /// <summary>Formats a number (or BigInt): rounded half away from zero, with the locale's separators.</summary>
        internal static string FormatNumber(IValue value, NumberOptions options)
        {
            NumberFormatInfo info = options.Culture.NumberFormat;
            string digits;
            bool negative;
            if (value is BigIntValue big)
            {
                negative = big.Value.Sign < 0;
                digits = Group(System.Numerics.BigInteger.Abs(big.Value).ToString(CultureInfo.InvariantCulture), options, info)
                    + (options.MinimumFractionDigits > 0 ? info.NumberDecimalSeparator + new string('0', options.MinimumFractionDigits) : "");
            }
            else
            {
                double number = Operations.ToArithmetic(value).AsDouble();
                if (double.IsNaN(number)) return "NaN";
                if (options.Style == "percent") number *= 100;
                negative = number < 0 || (number == 0 && double.IsNegative(number));
                number = Math.Abs(number);
                if (double.IsInfinity(number)) digits = "∞";
                else
                {
                    decimal rounded = Math.Round((decimal)number, Math.Min(options.MaximumFractionDigits, 28), MidpointRounding.AwayFromZero);
                    string plain = rounded.ToString("0." + new string('#', Math.Min(options.MaximumFractionDigits, 28)), CultureInfo.InvariantCulture);
                    int point = plain.IndexOf('.');
                    string whole = point < 0 ? plain : plain[..point];
                    string fraction = point < 0 ? "" : plain[(point + 1)..];
                    fraction = fraction.PadRight(options.MinimumFractionDigits, '0');
                    digits = Group(whole, options, info) + (fraction.Length > 0 ? info.NumberDecimalSeparator + fraction : "");
                    if (rounded == 0 && !double.IsNegative(Operations.ToArithmetic(value).AsDouble())) negative = false;
                }
            }

            string sign = negative ? "-" : "";
            switch (options.Style)
            {
                case "percent":
                    return sign + (info.PercentPositivePattern switch
                    {
                        0 => digits + " " + info.PercentSymbol,
                        2 => info.PercentSymbol + digits,
                        _ => digits + info.PercentSymbol,
                    });
                case "currency":
                    string symbol = CurrencySymbol(options.Currency!, options.Culture);
                    return sign + (info.CurrencyPositivePattern switch
                    {
                        1 => digits + symbol,
                        2 => symbol + " " + digits,
                        3 => digits + " " + symbol,
                        _ => symbol + digits,
                    });
                default:
                    return sign + digits;
            }
        }

        private static string Group(string whole, NumberOptions options, NumberFormatInfo info)
        {
            whole = whole.PadLeft(options.MinimumIntegerDigits, '0');
            if (!options.UseGrouping || whole.Length <= 3) return whole;
            StringBuilder grouped = new StringBuilder();
            for (int i = 0; i < whole.Length; i++)
            {
                if (i > 0 && (whole.Length - i) % 3 == 0) grouped.Append(info.NumberGroupSeparator);
                grouped.Append(whole[i]);
            }
            return grouped.ToString();
        }

        private static string CurrencySymbol(string code, CultureInfo culture)
        {
            // The locale's own currency uses its own symbol; others use the symbol JavaScript's en-US data does.
            try
            {
                RegionInfo region = new RegionInfo(culture.Name);
                if (region.ISOCurrencySymbol == code) return culture.NumberFormat.CurrencySymbol;
            }
            catch (ArgumentException) { }
            return code switch
            {
                "USD" => "$", "EUR" => "€", "GBP" => "£", "JPY" => "¥", "INR" => "₹", "CNY" => "CN¥", "KRW" => "₩",
                "AUD" => "A$", "CAD" => "CA$", "NZD" => "NZ$", "HKD" => "HK$", "MXN" => "MX$", "BRL" => "R$", "ILS" => "₪",
                _ => code,
            };
        }

        #endregion

        #region DateTimeFormat

        private static NativeFunction DateTimeFormatConstructor { get; } = new NativeFunction("DateTimeFormat", (thisValue, args) =>
        {
            CultureInfo culture = Locale(Arguments.Get(args, 0));
            IValue options = Arguments.Get(args, 1);
            string? dateStyle = Text(options, "dateStyle", "full", "long", "medium", "short");
            string? timeStyle = Text(options, "timeStyle", "full", "long", "medium", "short");
            string? weekday = Text(options, "weekday", "long", "short", "narrow");
            string? year = Text(options, "year", "numeric", "2-digit");
            string? month = Text(options, "month", "numeric", "2-digit", "long", "short", "narrow");
            string? day = Text(options, "day", "numeric", "2-digit");
            string? hour = Text(options, "hour", "numeric", "2-digit");
            string? minute = Text(options, "minute", "numeric", "2-digit");
            string? second = Text(options, "second", "numeric", "2-digit");
            bool? hour12 = Flag(options, "hour12");
            string? zoneName = Text(options, "timeZone");
            TimeZoneInfo zone = zoneName is null ? DateValue.LocalTimeZone : FindZone(zoneName);

            bool anyDate = weekday is not null || year is not null || month is not null || day is not null;
            bool anyTime = hour is not null || minute is not null || second is not null;
            if ((dateStyle is not null || timeStyle is not null) && (anyDate || anyTime))
                throw new ScriptException(new ErrorValue("TypeError", "Can't set option dateStyle or timeStyle together with other date or time options"));
            if (dateStyle is null && timeStyle is null && !anyDate && !anyTime) (year, month, day) = ("numeric", "numeric", "numeric");

            string pattern = Pattern(culture, dateStyle, timeStyle, weekday, year, month, day, hour, minute, second, hour12);
            IntlObject format = new IntlObject("DateTimeFormat", Resolved(
                ("locale", culture.Name), ("calendar", "gregory"), ("numberingSystem", "latn"), ("timeZone", zoneName ?? zone.Id),
                ("dateStyle", dateStyle), ("timeStyle", timeStyle), ("weekday", weekday), ("year", year), ("month", month), ("day", day),
                ("hour", hour), ("minute", minute), ("second", second), ("hour12", hour is null && timeStyle is null ? null : (object?)Uses12Hour(culture, hour12))));
            format.Method("format", formatArgs =>
            {
                IValue date = Arguments.Get(formatArgs, 0);
                double time = date switch
                {
                    UndefinedValue => DateValue.Now().Time,
                    DateValue d => d.Time,
                    _ => Operations.ToArithmetic(date).AsDouble(),
                };
                if (!double.IsFinite(time) || Math.Abs(time) > DateValue.MaxTime) throw RangeError("Invalid time value");
                DateTimeOffset utc = DateTimeOffset.FromUnixTimeMilliseconds((long)time);
                DateTimeOffset local = TimeZoneInfo.ConvertTime(utc, zone);
                string result = local.DateTime.ToString(pattern, culture);
                return new StringValue(result.Replace("{zone}", ZoneLabel(zone, utc)));
            });
            return format;
        }, new[] { SupportedLocalesOf() }) { InstanceTest = value => value is IntlObject { Kind: "DateTimeFormat" } };

        private static TimeZoneInfo FindZone(string name)
        {
            if (name.Equals("UTC", StringComparison.OrdinalIgnoreCase) || name.Equals("GMT", StringComparison.OrdinalIgnoreCase)) return TimeZoneInfo.Utc;
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(name);
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                throw RangeError($"Invalid time zone specified: {name}");
            }
        }

        private static string ZoneLabel(TimeZoneInfo zone, DateTimeOffset utc)
        {
            if (zone == TimeZoneInfo.Utc) return "UTC";
            TimeSpan offset = zone.GetUtcOffset(utc);
            if (offset == TimeSpan.Zero) return "GMT";
            string sign = offset < TimeSpan.Zero ? "-" : "+";
            offset = offset.Duration();
            return "GMT" + sign + offset.Hours + (offset.Minutes != 0 ? ":" + offset.Minutes.ToString("00") : "");
        }

        private static bool Uses12Hour(CultureInfo culture, bool? hour12) => hour12 ?? culture.DateTimeFormat.ShortTimePattern.Contains('h');

        /// <summary>A .NET format pattern for the options, following the locale's own order and separators.</summary>
        private static string Pattern(CultureInfo culture, string? dateStyle, string? timeStyle, string? weekday, string? year,
            string? month, string? day, string? hour, string? minute, string? second, bool? hour12)
        {
            DateTimeFormatInfo info = culture.DateTimeFormat;
            string datePart = "";
            if (dateStyle is not null)
            {
                datePart = dateStyle switch
                {
                    "full" => Named(info, "dddd", "numeric", "long", "numeric"),
                    "long" => Named(info, null, "numeric", "long", "numeric"),
                    "medium" => Named(info, null, "numeric", "short", "numeric"),
                    _ => Numeric(info, "2-digit", "numeric", "numeric"),
                };
            }
            else if (year is not null || month is not null || day is not null || weekday is not null)
            {
                string? weekdayFormat = weekday switch { "long" => "dddd", null => null, _ => "ddd" };
                datePart = month is "long" or "short" or "narrow"
                    ? Named(info, weekdayFormat, year, month, day)
                    : Numeric(info, year, month, day, weekdayFormat);
            }

            string timePart = "";
            if (timeStyle is not null)
            {
                timePart = Time(info, hour12, "numeric", "2-digit", timeStyle == "short" ? null : "2-digit");
                if (timeStyle is "long" or "full") timePart += " '{zone}'";
            }
            else if (hour is not null || minute is not null || second is not null)
                timePart = Time(info, hour12, hour, minute is null && second is not null ? "2-digit" : minute, second);

            return datePart.Length > 0 && timePart.Length > 0 ? datePart + (dateStyle is "full" or "long" ? " 'at' " : ", ") + timePart : datePart + timePart;
        }

        /// <summary>A date with the month as a name: the locale's long date pattern, keeping only the parts asked for.</summary>
        private static string Named(DateTimeFormatInfo info, string? weekday, string? year, string? month, string? day)
        {
            string pattern = info.LongDatePattern;
            pattern = Keep(pattern, 'd', day is null ? null : day == "2-digit" ? "dd" : "d");
            pattern = Keep(pattern, 'M', month == "long" ? "MMMM" : month == "narrow" ? "MMMMM" : "MMM");
            pattern = Keep(pattern, 'y', year is null ? null : year == "2-digit" ? "yy" : "yyyy");
            pattern = WithWeekday(pattern, weekday);
            return Tidy(pattern);
        }

        /// <summary>A date in numbers: the locale's short date pattern, keeping only the parts asked for.</summary>
        private static string Numeric(DateTimeFormatInfo info, string? year, string? month, string? day, string? weekday = null)
        {
            string pattern = info.ShortDatePattern;
            pattern = Keep(pattern, 'd', day is null ? null : day == "2-digit" ? "dd" : "d");
            pattern = Keep(pattern, 'M', month is null ? null : month == "2-digit" ? "MM" : "M");
            pattern = Keep(pattern, 'y', year is null ? null : year == "2-digit" ? "yy" : "yyyy");
            pattern = WithWeekday(Tidy(pattern), weekday);
            return pattern;
        }

        private static string WithWeekday(string pattern, string? weekday)
        {
            pattern = Keep(pattern, 'd', null, onlyWeekday: true);
            pattern = Tidy(pattern);
            if (weekday is null) return pattern;
            return pattern.Length == 0 ? weekday : weekday + ", " + pattern;
        }

        private static string Time(DateTimeFormatInfo info, bool? hour12, string? hour, string? minute, string? second)
        {
            bool twelve = hour12 ?? info.ShortTimePattern.Contains('h');
            StringBuilder pattern = new StringBuilder();
            if (hour is not null) pattern.Append(twelve ? (hour == "2-digit" ? "hh" : "h") : "HH");
            if (minute is not null) pattern.Append(pattern.Length > 0 ? ":" : "").Append(hour is null && minute == "numeric" ? "m" : "mm");
            if (second is not null) pattern.Append(pattern.Length > 0 ? ":" : "").Append(minute is null && hour is null && second == "numeric" ? "s" : "ss");
            if (hour is not null && twelve) pattern.Append(" tt");
            return pattern.ToString();
        }

        /// <summary>
        /// Replaces the run of <paramref name="letter"/> in a pattern with <paramref name="replacement"/>, or removes it
        /// (and the separator after it) when that's null. Day runs of three or more letters are weekdays, handled
        /// separately: <paramref name="onlyWeekday"/> picks them instead of the day of the month.
        /// </summary>
        private static string Keep(string pattern, char letter, string? replacement, bool onlyWeekday = false)
        {
            StringBuilder result = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < pattern.Length; i++)
            {
                char c = pattern[i];
                if (c == '\'') { quoted = !quoted; result.Append(c); continue; }
                if (quoted || c != letter) { result.Append(c); continue; }
                int start = i;
                while (i + 1 < pattern.Length && pattern[i + 1] == letter) i++;
                int length = i - start + 1;
                bool weekday = letter == 'd' && length >= 3;
                if (weekday != onlyWeekday) { result.Append(pattern, start, length); continue; }
                if (replacement is not null) { result.Append(replacement); continue; }
                // Drop the separator that follows, up to the next letter or quote.
                while (i + 1 < pattern.Length && !char.IsLetter(pattern[i + 1]) && pattern[i + 1] != '\'') i++;
            }
            return result.ToString();
        }

        /// <summary>Removes separators left at the ends of a pattern after parts were dropped.</summary>
        private static string Tidy(string pattern) => pattern.Trim(' ', ',', '.', '/', '-', ' ');

        #endregion

        #region Collator

        private static NativeFunction CollatorConstructor { get; } = new NativeFunction("Collator", (thisValue, args) =>
        {
            CollatorOptions options = ReadCollatorOptions(Arguments.Get(args, 0), Arguments.Get(args, 1));
            IntlObject collator = new IntlObject("Collator", Resolved(
                ("locale", options.Culture.Name), ("usage", "sort"), ("sensitivity", options.Sensitivity),
                ("ignorePunctuation", options.IgnorePunctuation), ("collation", "default"), ("numeric", options.Numeric), ("caseFirst", "false")));
            // compare is bound to the collator, so list.sort(collator.compare) works.
            collator.Method("compare", compareArgs => new IntegerValue(Compare(
                Arguments.Get(compareArgs, 0).AsString(), Arguments.Get(compareArgs, 1).AsString(), options)));
            return collator;
        }, new[] { SupportedLocalesOf() }) { InstanceTest = value => value is IntlObject { Kind: "Collator" } };

        internal sealed record CollatorOptions(CultureInfo Culture, string Sensitivity, bool Numeric, bool IgnorePunctuation);

        internal static CollatorOptions ReadCollatorOptions(IValue locales, IValue options) => new CollatorOptions(
            Locale(locales),
            Text(options, "sensitivity", "base", "accent", "case", "variant") ?? "variant",
            Flag(options, "numeric") ?? false,
            Flag(options, "ignorePunctuation") ?? false);

        /// <summary>-1, 0 or 1, by the locale's rules; with <c>numeric</c>, runs of digits compare by their value ("2" before "10").</summary>
        internal static int Compare(string a, string b, CollatorOptions options)
        {
            CompareOptions compareOptions = options.Sensitivity switch
            {
                "base" => CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace,
                "accent" => CompareOptions.IgnoreCase,
                "case" => CompareOptions.IgnoreNonSpace,
                _ => CompareOptions.None,
            };
            if (options.IgnorePunctuation) compareOptions |= CompareOptions.IgnoreSymbols;
            CompareInfo compare = options.Culture.CompareInfo;
            if (!options.Numeric) return Math.Sign(compare.Compare(a, b, compareOptions));

            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
                {
                    int startA = i, startB = j;
                    while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                    while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                    string digitsA = a[startA..i].TrimStart('0'), digitsB = b[startB..j].TrimStart('0');
                    int byValue = digitsA.Length != digitsB.Length ? digitsA.Length.CompareTo(digitsB.Length) : string.CompareOrdinal(digitsA, digitsB);
                    if (byValue != 0) return Math.Sign(byValue);
                }
                else
                {
                    int startA = i, startB = j;
                    while (i < a.Length && !char.IsAsciiDigit(a[i])) i++;
                    while (j < b.Length && !char.IsAsciiDigit(b[j])) j++;
                    int byText = compare.Compare(a[startA..i], b[startB..j], compareOptions);
                    if (byText != 0) return Math.Sign(byText);
                }
            }
            return (a.Length - i).CompareTo(b.Length - j) switch { < 0 => -1, > 0 => 1, _ => 0 };
        }

        #endregion

        private static KeyValuePair<string, IValue> SupportedLocalesOf() => new KeyValuePair<string, IValue>("supportedLocalesOf",
            new NativeFunction("supportedLocalesOf", (thisValue, args) =>
                new ListValue(Locales(Arguments.Get(args, 0)).Select(culture => (IValue)new StringValue(culture.Name)).ToList())));
    }
}

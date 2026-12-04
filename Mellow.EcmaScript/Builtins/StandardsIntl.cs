using System.Globalization;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal sealed partial class StandardsIntl
{
    private readonly Realm realm;
    private readonly ObjectValue intl;
    private static IntlData Data => IntlData.Current;

    private static readonly string[] sanctionedUnits =
    [
        "acre", "bit", "byte", "celsius", "centimeter", "day", "degree", "fahrenheit", "fluid-ounce", "foot",
        "gallon", "gigabit", "gigabyte", "gram", "hectare", "hour", "inch", "kilobit", "kilobyte", "kilogram",
        "kilometer", "liter", "megabit", "megabyte", "meter", "microsecond", "mile", "mile-scandinavian", "milliliter",
        "millimeter", "millisecond", "minute", "month", "nanosecond", "ounce", "percent", "petabyte", "pound",
        "second", "stone", "terabit", "terabyte", "week", "yard", "year",
    ];

    internal static ObjectValue Create(Realm realm)
    {
        StandardsIntl standard = new(realm);
        standard.AddLocale();
        standard.AddCollator();
        standard.AddPluralRules();
        standard.AddListFormat();
        standard.AddRelativeTimeFormat();
        standard.AddNumberFormat();
        standard.AddDisplayNames();
        standard.AddSegmenter();
        standard.AddDateTimeFormat();
        standard.AddDurationFormat();
        return standard.intl;
    }

    private StandardsIntl(Realm realm)
    {
        this.realm = realm;
        intl = new ObjectValue(realm.ObjectPrototype);
        intl.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("Intl"), false, false, true);
        Method(intl, "getCanonicalLocales", 1, (_, args) => TextList(IntlLocaleId.CanonicalizeList(Arguments.Get(args, 0))
            .Select(locale => locale.ToString())));
        Method(intl, "supportedValuesOf", 1, (_, args) => SupportedValues(Arguments.Get(args, 0).AsString()));
    }

    private static ListValue SupportedValues(string key)
    {
        IEnumerable<string> values = key switch
        {
            "calendar" => calendars,
            "collation" => new[] { "de", "es", "sv", "zh", "ja", "ko", "da" }.SelectMany(AvailableCollations),
            "currency" => Data.Values["cu"].Select(value => value.ToUpperInvariant()),
            "numberingSystem" => Data.NumberingSystems.Keys,
            "timeZone" => Data.TimeZones.Values,
            "unit" => sanctionedUnits,
            _ => throw RangeError($"Invalid Intl.supportedValuesOf key '{key}'"),
        };
        return TextList(values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    private static ListValue SupportedLocales(IReadOnlyList<IValue> args)
    {
        IReadOnlyList<IntlLocaleId> locales = IntlLocaleId.CanonicalizeList(Arguments.Get(args, 0));
        IValue options = Options(Arguments.Get(args, 1), coerce: true);
        TextOption(options, "localeMatcher", "lookup", "best fit");
        return TextList(locales.Where(locale => locale.SupportedBase() is not null).Select(locale => locale.ToString()));
    }

    private NativeFunction Method(ObjectValue target, string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> body)
    {
        NativeFunction function = new NativeFunction(name, body) { Arity = arity }.InRealm(realm);
        target.DefineOwn(new StringValue(name), function, enumerable: false);
        return function;
    }

    private void Getter(ObjectValue target, string name, Func<IValue, IValue> body) =>
        target.DefineAccessor(new StringValue(name), new NativeFunction("get " + name, (receiver, _) => body(receiver))
            .InRealm(realm), null, enumerable: false);

    private void AddConstructor(NativeFunction constructor) =>
        intl.DefineOwn(new StringValue(constructor.Name), constructor, enumerable: false);

    private ServiceConstructor CreateService(string name, int arity, ObjectValue prototype,
        Func<IReadOnlyList<IValue>, IValue, IValue> create, bool callable = false, bool legacy = false)
    {
        ServiceConstructor constructor = new(name, arity, realm, prototype, create, callable, legacy);
        realm.IntlPrototypes.Add(name, prototype);
        prototype.DefineOwn(new StringValue("constructor"), constructor, enumerable: false);
        prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("Intl." + name), false, false, true);
        Method(realm.NativeProperties(constructor), "supportedLocalesOf", 1, (_, args) => SupportedLocales(args));
        AddConstructor(constructor);
        return constructor;
    }

    private static IValue Options(IValue value, bool coerce)
    {
        if (value is UndefinedValue) return new ObjectValue(NullValue.Instance);
        if (coerce) return Conversions.ToObject(value);
        return PropertyAccess.IsObject(value) ? value : throw IntlLocaleId.TypeError("Intl options must be an object");
    }

    private static string? TextOption(IValue options, string name, params string[] values)
    {
        IValue value = IntlLocaleId.Read(options, name);
        if (value is UndefinedValue) return null;
        string text = value.AsString();
        if (values.Length != 0 && !values.Contains(text, StringComparer.Ordinal))
            throw RangeError($"Invalid Intl option '{name}'");
        return text;
    }

    private static int? NumberOption(IValue options, string name, int minimum, int maximum)
    {
        IValue value = IntlLocaleId.Read(options, name);
        if (value is UndefinedValue) return null;
        double number = Operations.ToArithmetic(value).AsDouble();
        if (double.IsNaN(number) || number < minimum || number > maximum) throw RangeError($"Invalid Intl option '{name}'");
        return (int)Math.Floor(number);
    }

    private static ScriptException RangeError(string message) => new(new ErrorValue("RangeError", message));

    private static IValue Text(string? text) => text is null ? UndefinedValue.Instance : new StringValue(text);

    private static ListValue TextList(IEnumerable<string> items) => new(items.Select(item => (IValue)new StringValue(item)));

    private static ObjectValue Record(params (string Name, IValue Value)[] entries)
    {
        ObjectValue result = Realm.NewObject();
        foreach ((string name, IValue value) in entries) result.DefineOwn(new StringValue(name), value);
        return result;
    }

    private static CultureInfo LocaleCulture(IntlLocaleId locale) => IntlLocaleId.Culture([locale]);

    private static IValue UnwrapLegacy(IValue receiver, string constructor)
    {
        Realm realm = Realm.Current;
        ObjectValue prototype = realm.IntlPrototypes[constructor];
        return Inherits(receiver, prototype) ? PropertyAccess.Get(receiver, realm.IntlFallbackSymbol, receiver) : receiver;
    }

    private static bool Inherits(IValue value, ObjectValue prototype)
    {
        while (PropertyAccess.IsObject(value))
        {
            value = PropertyAccess.PrototypeOf(value);
            if (ReferenceEquals(value, prototype)) return true;
        }
        return false;
    }

    private sealed class NegotiatedLocale
    {
        private readonly IntlLocaleId? request;
        private readonly SortedDictionary<string, string> extension = new(StringComparer.Ordinal);

        internal NegotiatedLocale(IReadOnlyList<IntlLocaleId> requested)
        {
            foreach (IntlLocaleId locale in requested)
            {
                if (locale.SupportedBase() is not string candidate) continue;
                request = locale;
                Base = candidate;
                Culture = CultureInfo.GetCultureInfo(candidate);
                return;
            }
            Base = IntlMethods.DefaultLocale;
            Culture = CultureInfo.GetCultureInfo(Base);
        }

        internal string Base { get; }
        internal CultureInfo Culture { get; }
        internal string Name => extension.Count == 0 ? Base :
            Base + "-u-" + string.Join('-', extension.Select(item => item.Value == "true" ? item.Key : item.Key + "-" + item.Value));

        internal string Resolve(string key, string? option, string defaultValue, Func<string, bool> accepts)
        {
            string result = defaultValue;
            string? preferred = request?.UnicodeValue(key);
            if (preferred is not null && accepts(preferred))
            {
                extension[key] = preferred;
                result = preferred;
            }
            if (option is not null && accepts(option) && option != result)
            {
                extension.Remove(key);
                result = option;
            }
            return result;
        }

        internal void RemoveExtension(string key) => extension.Remove(key);
    }

    private sealed class ServiceConstructor : NativeFunction, IConstructor
    {
        private readonly ObjectValue prototype;
        private readonly Func<IReadOnlyList<IValue>, IValue, IValue> create;

        internal ServiceConstructor(string name, int arity, Realm realm, ObjectValue prototype,
            Func<IReadOnlyList<IValue>, IValue, IValue> create, bool callable, bool legacy = false)
            : base(name, (receiver, args) =>
            {
                using IDisposable scope = realm.Enter();
                if (!callable) throw IntlLocaleId.TypeError($"Intl.{name} requires new");
                IValue result = create(args, prototype);
                if (!legacy || !Inherits(receiver, prototype)) return result;
                ObjectOperations.Define(receiver, realm.IntlFallbackSymbol,
                    new PropertyDescriptor(false, false, result, false), throwing: true);
                return receiver;
            })
        {
            Arity = arity;
            FunctionRealm = realm;
            PrototypeObject = () => prototype;
            this.prototype = prototype;
            this.create = create;
        }

        public IValue Construct(IReadOnlyList<IValue> args, IFunction newTarget)
        {
            using IDisposable scope = FunctionRealm!.Enter();
            IValue requested = IntlLocaleId.Read(newTarget, "prototype");
            IValue selected = PropertyAccess.IsObject(requested) ? requested :
                CallOperations.RealmOf(newTarget).IntlPrototypes.GetValueOrDefault(Name, prototype);
            return create(args, selected);
        }
    }
}

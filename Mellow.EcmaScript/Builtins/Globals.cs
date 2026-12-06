using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// Built-in global names available to every script: the <c>Math</c>, <c>Number</c>, <c>Object</c> and <c>JSON</c> namespaces
    /// and the functions <c>parseInt</c>, <c>parseFloat</c>, <c>isNaN</c> and <c>isFinite</c>. They follow JavaScript
    /// unless noted.
    /// </summary>
    /// <remarks>
    /// <see cref="Context"/> falls back to these when a name isn't declared anywhere, so a script's own variables
    /// shadow them. They're shared and read-only.
    /// </remarks>
    public static partial class Globals
    {
        private static readonly Dictionary<string, IValue> globals = new Dictionary<string, IValue>
        {
            ["Math"] = CreateMath(),
            ["Number"] = CreateNumber(),
            ["Object"] = CreateObject(),
            ["JSON"] = Json.Create(),
            ["RegExp"] = RegexMethods.Constructor,
            ["Date"] = DateMethods.Constructor,
            ["String"] = CreateString(),
            ["Map"] = CollectionMethods.MapConstructor,
            ["Set"] = CollectionMethods.SetConstructor,
            ["Promise"] = PromiseConstructor.Instance,
            ["Symbol"] = SymbolConstructor.Instance,
            ["BigInt"] = BigIntConstructor.Instance,
            ["Reflect"] = ReflectMethods.Reflect,
            ["Proxy"] = ReflectMethods.Proxy,
            ["WeakMap"] = WeakCollections.WeakMapConstructor,
            ["WeakSet"] = WeakCollections.WeakSetConstructor,
            ["WeakRef"] = WeakRefValue.Constructor,
            ["FinalizationRegistry"] = FinalizationRegistryValue.Constructor,
            ["Iterator"] = IteratorHelpers.Constructor,
            ["encodeURIComponent"] = WebMethods.EncodeURIComponent,
            ["encodeURI"] = WebMethods.EncodeURI,
            ["decodeURIComponent"] = WebMethods.DecodeURIComponent,
            ["decodeURI"] = WebMethods.DecodeURI,
            ["structuredClone"] = WebMethods.StructuredClone,
            ["ArrayBuffer"] = BinaryData.ArrayBufferConstructor,
            ["DataView"] = BinaryData.DataViewConstructor,
            ["Intl"] = IntlMethods.Create(),
            ["Int8Array"] = BinaryData.ConstructorFor(TypedArrayKind.Int8),
            ["Uint8Array"] = BinaryData.ConstructorFor(TypedArrayKind.Uint8),
            ["Uint8ClampedArray"] = BinaryData.ConstructorFor(TypedArrayKind.Uint8Clamped),
            ["Int16Array"] = BinaryData.ConstructorFor(TypedArrayKind.Int16),
            ["Uint16Array"] = BinaryData.ConstructorFor(TypedArrayKind.Uint16),
            ["Int32Array"] = BinaryData.ConstructorFor(TypedArrayKind.Int32),
            ["Uint32Array"] = BinaryData.ConstructorFor(TypedArrayKind.Uint32),
            ["Float32Array"] = BinaryData.ConstructorFor(TypedArrayKind.Float32),
            ["Float64Array"] = BinaryData.ConstructorFor(TypedArrayKind.Float64),
            ["BigInt64Array"] = BinaryData.ConstructorFor(TypedArrayKind.BigInt64),
            ["BigUint64Array"] = BinaryData.ConstructorFor(TypedArrayKind.BigUint64),
            ["Array"] = ArrayConstructor,
            ["Boolean"] = CreateBoolean(),
            ["eval"] = Evaluation.Eval,
            ["Function"] = CreateFunction(),
            ["setTimeout"] = TimerMethods.SetTimeout,
            ["setInterval"] = TimerMethods.SetInterval,
            ["clearTimeout"] = TimerMethods.ClearTimeout,
            ["clearInterval"] = TimerMethods.ClearInterval,
            ["queueMicrotask"] = TimerMethods.QueueMicrotask,
            ["Infinity"] = new NumberValue(double.PositiveInfinity),
            ["NaN"] = new NumberValue(double.NaN),
            ["Error"] = ErrorConstructor("Error"),
            ["TypeError"] = ErrorConstructor("TypeError"),
            ["RangeError"] = ErrorConstructor("RangeError"),
            ["SyntaxError"] = ErrorConstructor("SyntaxError"),
            ["ReferenceError"] = ErrorConstructor("ReferenceError"),
            ["EvalError"] = ErrorConstructor("EvalError"),
            ["URIError"] = ErrorConstructor("URIError"),
            ["parseInt"] = Member("parseInt", 2, ParseInt).Value,
            ["parseFloat"] = Member("parseFloat", 1, ParseFloat).Value,
            ["isNaN"] = Member("isNaN", 1, args => BooleanValue.From(double.IsNaN(TestNumber(args)))).Value,
            ["isFinite"] = Member("isFinite", 1, args => BooleanValue.From(double.IsFinite(TestNumber(args)))).Value,
        };

        /// <summary>The built-in global called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => globals.TryGetValue(name, out IValue? value) ? value : UndefinedValue.Instance;

        public static IEnumerable<string> Names => globals.Keys;

        internal static bool IsNativeConstructor(NativeFunction function) =>
            ReferenceEquals(Get(function.Name), function) && function.Name is
                "Object" or "Number" or "String" or "Boolean" or "Array" or "Date" or "RegExp" or
                "Map" or "Set" or "WeakMap" or "WeakSet" or "WeakRef" or "FinalizationRegistry" or
                "ArrayBuffer" or "DataView" or "Int8Array" or "Uint8Array" or "Uint8ClampedArray" or
                "Int16Array" or "Uint16Array" or "Int32Array" or "Uint32Array" or "Float32Array" or
                "Float64Array" or "BigInt64Array" or "BigUint64Array";

        private static NativeFunction ErrorConstructor(string name) => new ErrorConstructor(name);

        private static NativeFunction Function(string name, Func<IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(args));

        private static KeyValuePair<string, IValue> Member(string name, Func<IReadOnlyList<IValue>, IValue> implementation) =>
            new KeyValuePair<string, IValue>(name, Function(name, implementation));

        private static KeyValuePair<string, IValue> Member(string name, int arity, Func<IReadOnlyList<IValue>, IValue> implementation) =>
            new(name, new NativeFunction(name, (_, args) => implementation(args)) { Arity = arity });

        private static KeyValuePair<string, IValue> Constant(string name, IValue value) => new KeyValuePair<string, IValue>(name, value);

        #region String

        /// <summary>
        /// <c>String(value)</c> converts a value to text as <c>+</c> does (<c>String()</c> is <c>""</c>), and
        /// <c>String.raw</c> is the tag that builds a template's text as written, without resolving its escapes.
        /// </summary>
        private static NativeFunction CreateString() => new NativeFunction(
            "String",
            (thisValue, args) => new StringValue(args.Count == 0 ? "" : args[0] is SymbolValue symbol ? symbol.ToString() : args[0].AsString()),
            new[] { Member("raw", 1, StringRaw) }.Concat(AddedString()))
            {
                PrototypeObject = () => Realm.Current.StringPrototype,
                InstanceTest = value => value is PrimitiveObject { Value: StringValue },
                Arity = 1,
            };

        /// <summary>
        /// <c>String.raw`a\n${x}`</c> gives <c>a\n</c> and the value of <c>x</c>, with the backslash kept. As in
        /// JavaScript, it can also be called directly, with anything that has a <c>raw</c> list:
        /// <c>String.raw({raw: ["a", "b"]}, 1)</c> is <c>"a1b"</c>.
        /// </summary>
        private static IValue StringRaw(IReadOnlyList<IValue> args)
        {
            IValue strings = Arguments.Get(args, 0);
            if (Realm.Current.IsStandards)
            {
                IValue template = Conversions.ToObject(strings);
                IValue rawStrings = Conversions.ToObject(PropertyAccess.Get(template, new StringValue("raw"), template));
                long lengthOfRaw = (long)Math.Clamp(Operations.ToIntegerOrInfinity(
                    PropertyAccess.Get(rawStrings, new StringValue("length"), rawStrings)), 0, Operations.MaxExactInteger - 1d);
                System.Text.StringBuilder result = new();
                for (long index = 0; index < lengthOfRaw; index++)
                {
                    StringValue key = new(index.ToString(CultureInfo.InvariantCulture));
                    Operations.AppendChecked(result, PropertyAccess.Get(rawStrings, key, rawStrings).AsString());
                    if (index + 1 < lengthOfRaw && index + 1 < args.Count) Operations.AppendChecked(result, args[(int)index + 1].AsString());
                }
                return new StringValue(result.ToString());
            }
            if (Operations.IsNullish(strings))
                throw new ScriptException(new ErrorValue("TypeError", "String.raw expects a template, or an object with a raw list"));

            IValue raw = strings[new StringValue("raw")];
            if (Operations.IsNullish(raw))
                throw new ScriptException(new ErrorValue("TypeError", "String.raw expects a template, or an object with a raw list"));

            double length = Coerce(raw[new StringValue("length")]);
            int count = double.IsFinite(length) && length > 0 ? (int)Math.Min(length, int.MaxValue) : 0;

            var builder = new System.Text.StringBuilder();
            for (int index = 0; index < count; index++)
            {
                Operations.AppendChecked(builder, raw[new IntegerValue(index)].AsString());
                if (index + 1 < count && index + 1 < args.Count) Operations.AppendChecked(builder, args[index + 1].AsString());
            }
            return new StringValue(builder.ToString());
        }

        #endregion

        #region Math

        private static NamespaceValue CreateMath() => new NamespaceValue("Math", new[]
        {
            Constant("PI", new NumberValue(Math.PI)),
            Constant("E", new NumberValue(Math.E)),

            // These keep integers as integers.
            // Math.Abs(long.MinValue) would overflow, so that one becomes a number.
            Member("abs", 1, args => Arguments.Get(args, 0) is IntegerValue integer && integer.Value != long.MinValue
                ? new IntegerValue(Math.Abs(integer.Value))
                : new NumberValue(Math.Abs(Number(args, 0)))),
            // .NET's Math.Sign throws for NaN; JavaScript returns NaN.
            Member("sign", 1, args =>
            {
                double x = Number(args, 0);
                return Whole(double.IsNaN(x) || x == 0 ? x : Math.Sign(x));
            }),
            Member("min", 2, args => Extreme(args, preferLower: true)),
            Member("max", 2, args => Extreme(args, preferLower: false)),
            Member("pow", 2, args => Realm.Current.IsStandards ? Whole(StandardsMath.Power(Number(args, 0), Number(args, 1)))
                : Operations.Power(Arguments.Get(args, 0), Arguments.Get(args, 1))),

            // Unlike JavaScript, which has a single number type, these return integers so the result can be used as an index.
            Member("floor", 1, args => Whole(Math.Floor(Number(args, 0)))),
            Member("ceil", 1, args => Whole(Math.Ceiling(Number(args, 0)))),
            Member("trunc", 1, args => Whole(Math.Truncate(Number(args, 0)))),
            // Halves round up, as in JavaScript: Math.round(-2.5) is -2.
            Member("round", 1, args => Round(Number(args, 0))),
            Member("f16round", 1, args => Whole((double)(Half)Operations.ToArithmetic(Arguments.Get(args, 0)).AsDouble())),

            MathFunction("sqrt", Math.Sqrt), MathFunction("cbrt", Math.Cbrt), MathFunction("exp", Math.Exp),
            MathFunction("log", Math.Log), MathFunction("log2", Math.Log2), MathFunction("log10", Math.Log10),
            MathFunction("sin", Math.Sin), MathFunction("cos", Math.Cos), MathFunction("tan", Math.Tan),
            MathFunction("asin", Math.Asin), MathFunction("acos", Math.Acos), MathFunction("atan", Math.Atan),
            Member("atan2", 2, args => new NumberValue(Math.Atan2(Number(args, 0), Number(args, 1)))),
            Member("hypot", 2, args => new NumberValue(Realm.Current.IsStandards ? StandardsMath.Hypot(args.Select(arg => Operations.ToArithmetic(arg).AsDouble()))
                : Math.Sqrt(args.Sum(arg => arg.AsDouble() * arg.AsDouble())))),
            Member("random", args => new NumberValue(Random.Shared.NextDouble())),
        }.Concat(AddedMath()));

        private static double Number(IReadOnlyList<IValue> args, int index)
        {
            IValue value = Arguments.Get(args, index);
            return Realm.Current.IsStandards ? Operations.ToArithmetic(value).AsDouble() :
                value is UndefinedValue ? double.NaN : value.AsDouble();
        }

        /// <summary>A whole-number result as an integer, or as a number if it's out of range (or NaN/infinite).</summary>
        /// <summary>A whole result: an integer within the exact range, otherwise (including -0) a number.</summary>
        private static IValue Whole(double value) => Operations.FromDouble(value);

        /// <summary>
        /// <c>Math.round</c>: halves round up, towards +Infinity. A negative number that rounds to zero gives -0, as in
        /// JavaScript.
        /// </summary>
        private static IValue Round(double value)
        {
            double floor = Math.Floor(value);
            double rounded = double.IsFinite(value) && value - floor >= 0.5 ? floor + 1 : floor;
            return Whole(rounded == 0 && (value < 0 || double.IsNegative(value)) ? -0.0 : rounded);
        }

        private static IValue Extreme(IReadOnlyList<IValue> args, bool preferLower)
        {
            double best = preferLower ? double.PositiveInfinity : double.NegativeInfinity;
            foreach (IValue argument in args)
            {
                double candidate = Realm.Current.IsStandards ? Operations.ToArithmetic(argument).AsDouble() : argument.AsDouble();
                best = preferLower ? Math.Min(best, candidate) : Math.Max(best, candidate);
            }
            return Operations.FromDouble(best);
        }

        #endregion

        #region Number and parsing

        /// <summary>
        /// <c>Number(value)</c> converts a value to a number as <c>+value</c> does, except that a BigInt is allowed;
        /// <c>Number()</c> is 0. Its members are the number helpers, and <c>Number.prototype</c> has the methods.
        /// </summary>
        private static NativeFunction CreateNumber() => new NativeFunction("Number", (thisValue, args) =>
        {
            if (args.Count == 0) return new IntegerValue(0);
            IValue value = Operations.ToNumeric(args[0]);
            return value is BigIntValue big ? NumberFromBigInt(big) : value;
        }, new[]
        {
            Member("isInteger", 1, args => BooleanValue.From(Arguments.Get(args, 0) switch
            {
                IntegerValue => true,
                NumberValue number => double.IsFinite(number.Value) && number.Value == Math.Floor(number.Value),
                _ => false,
            })),
            // Unlike the global isNaN and isFinite, these don't convert their argument: only numbers can be NaN or finite.
            Member("isNaN", 1, args => BooleanValue.From(Arguments.Get(args, 0) is NumberValue number && double.IsNaN(number.Value))),
            Member("isFinite", 1, args => BooleanValue.From(Arguments.Get(args, 0) switch
            {
                IntegerValue => true,
                NumberValue number => double.IsFinite(number.Value),
                _ => false,
            })),
            Member("parseInt", ParseInt),
            Member("parseFloat", ParseFloat),
            Constant("MAX_SAFE_INTEGER", new IntegerValue(9007199254740991)),
            Constant("MIN_SAFE_INTEGER", new IntegerValue(-9007199254740991)),
            // The gap between 1 and the next double, as in JavaScript. (.NET's double.Epsilon is the smallest positive double.)
            Constant("EPSILON", new NumberValue(Math.Pow(2, -52))),
            Constant("NaN", new NumberValue(double.NaN)),
            Constant("POSITIVE_INFINITY", new NumberValue(double.PositiveInfinity)),
            Constant("NEGATIVE_INFINITY", new NumberValue(double.NegativeInfinity)),
        }.Concat(AddedNumber()))
        {
            PrototypeObject = () => Realm.Current.NumberPrototype,
            Arity = 1,
            InstanceTest = value => value is PrimitiveObject { Value: IntegerValue or NumberValue },
        };

        /// <summary>
        /// <c>parseInt(text, radix?)</c>: reads an optional sign and as many digits as are valid in the radix, ignoring
        /// leading whitespace and anything after the digits (<c>parseInt("42px")</c> is 42). Returns NaN if there are
        /// no digits. Without a radix, a <c>0x</c> prefix means hexadecimal.
        /// </summary>
        private static IValue ParseInt(IReadOnlyList<IValue> args)
        {
            bool standards = Realm.Current.IsStandards;
            string text = NumericPrefix(args);
            int radix = standards ? Operations.ToInt32(Arguments.Get(args, 1)) : Arguments.Integer(args, 1, 0);
            if (radix != 0 && (radix < 2 || radix > 36)) return new NumberValue(double.NaN);

            int position = 0;
            bool negative = false;
            if (position < text.Length && (text[position] == '+' || text[position] == '-'))
            {
                negative = text[position] == '-';
                position++;
            }

            if ((radix == 0 || radix == 16) && text.Length - position >= 2 && text[position] == '0' && (text[position + 1] == 'x' || text[position + 1] == 'X'))
            {
                radix = 16;
                position += 2;
            }
            if (radix == 0) radix = 10;

            if (standards)
            {
                BigInteger integer = 0;
                int first = position;
                for (; position < text.Length; position++)
                {
                    int digit = DigitValue(text[position]);
                    if (digit < 0 || digit >= radix) break;
                    // Once the magnitude overflows binary64, more significant digits cannot bring it back into range.
                    if (integer.GetBitLength() <= 1024) integer = integer * radix + digit;
                }
                if (position == first) return new NumberValue(double.NaN);
                double magnitude = NumberValue.RoundBinaryInteger(integer);
                return Operations.FromDouble(negative ? -magnitude : magnitude);
            }

            long result = 0;
            int start = position;
            for (; position < text.Length; position++)
            {
                int digit = DigitValue(text[position]);
                if (digit < 0 || digit >= radix) break;
                result = unchecked(result * radix + digit);
            }

            if (position == start) return new NumberValue(double.NaN);
            return new IntegerValue(negative ? -result : result);
        }

        private static int DigitValue(char character) => character switch
        {
            >= '0' and <= '9' => character - '0',
            >= 'a' and <= 'z' => character - 'a' + 10,
            >= 'A' and <= 'Z' => character - 'A' + 10,
            _ => -1,
        };

        private static readonly Regex leadingFloat = new Regex(@"^[+-]?([0-9]+\.?[0-9]*|\.[0-9]+)([eE][+-]?[0-9]+)?", RegexOptions.Compiled);

        /// <summary>
        /// <c>parseFloat(text)</c>: reads the longest number at the start of the text, ignoring leading whitespace and
        /// anything after it (<c>parseFloat("3.5kg")</c> is 3.5). Returns NaN if there's no number.
        /// </summary>
        private static IValue ParseFloat(IReadOnlyList<IValue> args)
        {
            string text = NumericPrefix(args);
            if (text.StartsWith("Infinity", StringComparison.Ordinal) || text.StartsWith("+Infinity", StringComparison.Ordinal))
                return new NumberValue(double.PositiveInfinity);
            if (text.StartsWith("-Infinity", StringComparison.Ordinal)) return new NumberValue(double.NegativeInfinity);

            Match match = leadingFloat.Match(text);
            return new NumberValue(match.Success ? double.Parse(match.Value, CultureInfo.InvariantCulture) : double.NaN);
        }

        private static string NumericPrefix(IReadOnlyList<IValue> args) => Realm.Current.IsStandards
            ? Operations.TrimNumericText(Arguments.Get(args, 0).AsString())
            : Arguments.Text(args, 0, "").TrimStart();

        /// <summary>Converts a value to a number the way the global isNaN and isFinite do: text that isn't a number is NaN.</summary>
        private static double Coerce(IValue value) => value switch
        {
            IntegerValue integer => integer.Value,
            NumberValue number => number.Value,
            BooleanValue boolean => boolean.Value ? 1 : 0,
            NullValue => 0,
            StringValue text => text.Value.Trim().Length == 0 ? 0
                : double.TryParse(text.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : double.NaN,
            _ => double.NaN,
        };

        private static double TestNumber(IReadOnlyList<IValue> args) =>
            Realm.Current.IsStandards ? Number(args, 0) : Coerce(Arguments.Get(args, 0));

        #endregion

        #region Object

        /// <summary>
        /// <c>Object(value)</c> gives the value if it's an object, or a new empty object for <c>null</c> and
        /// <c>undefined</c>. (This language has no wrapper objects, so a primitive is given back as it is.) Its members
        /// are the object helpers, and <c>Object.prototype</c> is what every object inherits.
        /// </summary>
        private static NativeFunction CreateObject() => new NativeFunction("Object", (thisValue, args) =>
        {
            IValue value = Arguments.Get(args, 0);
            if (Operations.IsNullish(value)) return Realm.NewObject();
            return Realm.Current.IsStandards ? Conversions.ToObject(value) : value;
        }, new[]
        {
            // As in JavaScript, these leave out symbol keys: see getOwnPropertySymbols.
            Member("keys", 1, args => new ListValue(Realm.Current.IsStandards
                ? ObjectOperations.EnumerableOwnKeys(Conversions.ToObject(Arguments.Get(args, 0)), stringsOnly: true)
                : OwnProperties(args, "keys").Where(NotSymbol).Select(property => property.Key))),
            Member("values", 1, args => new ListValue(OwnProperties(args, "values").Where(NotSymbol).Select(property => property.Value).ToArray())),
            Member("entries", 1, args => new ListValue(OwnProperties(args, "entries").Where(NotSymbol)
                .Select(property => (IValue)new ListValue(new[] { property.Key, property.Value })).ToArray())),
            Member("getOwnPropertySymbols", 1, args => new ListValue(Realm.Current.IsStandards
                ? Reflection.OwnKeys(Conversions.ToObject(Arguments.Get(args, 0)), includeHidden: true).Where(key => key is SymbolValue)
                : Arguments.Get(args, 0) switch
            {
                ListValue { IsExotic: true } list => list.ArrayOwnKeys(includeHidden: true).OfType<SymbolValue>().ToArray<IValue>(),
                ObjectValue obj => obj.AllOwnKeys.Select(key => key.Key).OfType<SymbolValue>().ToArray<IValue>(),
                _ => Array.Empty<IValue>(),
            })),
            Member("fromEntries", 1, args =>
            {
                ObjectValue result = Realm.NewObject();
                if (Realm.Current.IsStandards)
                {
                    NativeFunction add = new("", (_, pair) =>
                    {
                        result.DefineOwn(ObjectOperations.ToPropertyKey(pair[0]), pair[1]);
                        return UndefinedValue.Instance;
                    });
                    StandardsCollections.AddEntriesFromIterable(result, Arguments.Get(args, 0), add, pairs: true);
                    return result;
                }
                if (Arguments.Get(args, 0) is MapValue map)
                {
                    foreach (KeyValuePair<IValue, IValue> entry in map.Entries) result[entry.Key] = entry.Value;
                    return result;
                }
                if (Arguments.Get(args, 0) is not ListValue entries) throw new Exception("Object.fromEntries expects a list of [key, value] pairs");
                foreach (IValue entry in entries.Items)
                {
                    if (entry is not ListValue pair || pair.Items.Count < 2) throw new Exception("Object.fromEntries expects a list of [key, value] pairs");
                    result[pair.Items[0]] = pair.Items[1];
                }
                return result;
            }),
            Member("assign", 2, args =>
            {
                if (Realm.Current.IsStandards)
                {
                    IValue destination = Conversions.ToObject(Arguments.Get(args, 0));
                    foreach (IValue value in args.Skip(1))
                    {
                        if (Operations.IsNullish(value)) continue;
                        IValue source = Conversions.ToObject(value);
                        foreach (IValue key in ObjectOperations.EnumerableOwnKeys(source))
                            if (!ObjectOperations.Set(destination, key, PropertyAccess.Get(source, key, source), destination))
                                throw new ScriptException(new ErrorValue("TypeError", $"Cannot assign property '{key}'"));
                    }
                    return destination;
                }
                if (Arguments.Get(args, 0) is not ObjectValue target) throw new Exception("Object.assign expects an object to copy into");
                foreach (IValue source in args.Skip(1))
                {
                    if (source is ObjectValue sourceObject)
                        foreach (KeyValuePair<IValue, IValue> property in sourceObject.OwnProperties.ToArray())
                            target[property.Key] = property.Value;
                }
                return target;
            }),
            Member("hasOwn", 2, args => BooleanValue.From(Realm.Current.IsStandards
                ? PrototypeMethods.HasOwn(Conversions.ToObject(Arguments.Get(args, 0)), ObjectOperations.ToPropertyKey(Arguments.Get(args, 1)))
                : Arguments.Get(args, 0) switch
            {
                ObjectValue value => value.HasOwn(Arguments.Get(args, 1)),
                ErrorValue error => error.HasOwn(Arguments.Get(args, 1)),
                _ => false,
            })),
            // Object.create(proto) makes an empty object whose prototype is proto (or none, for null).
            Member("create", 2, args =>
            {
                IValue prototype = Arguments.Get(args, 0);
                if (prototype is not NullValue && !PropertyAccess.IsObject(prototype))
                    throw new ScriptException(new ErrorValue("TypeError", $"Object prototype may only be an Object or null: {ValueFormatter.FormatNested(prototype)}"));
                ObjectValue result = new(prototype is NullValue ? UndefinedValue.Instance : prototype);
                IValue properties = Arguments.Get(args, 1);
                return Realm.Current.IsStandards && properties is not UndefinedValue
                    ? ObjectOperations.DefineProperties(result, properties) : result;
            }),
            Member("getPrototypeOf", 1, args =>
            {
                IValue argument = Arguments.Get(args, 0);
                IValue prototype = PropertyAccess.PrototypeOf(Realm.Current.IsStandards ? Conversions.ToObject(argument) : argument);
                return prototype is UndefinedValue ? NullValue.Instance : prototype;
            }),
        }.Concat(AddedObject())) { PrototypeObject = () => Realm.Current.ObjectPrototype, InstanceTest = IsObjectInstance, Arity = 1 };

        private static bool NotSymbol(KeyValuePair<IValue, IValue> property) => property.Key is not SymbolValue;

        private static IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties(IReadOnlyList<IValue> args, string method)
        {
            IValue argument = Arguments.Get(args, 0);
            if (Realm.Current.IsStandards)
            {
                IValue value = Conversions.ToObject(argument);
                return ObjectOperations.EnumerableOwnKeys(value, stringsOnly: true)
                    .Select(key => new KeyValuePair<IValue, IValue>(key, PropertyAccess.Get(value, key, value)));
            }
            return argument switch
            {
                ObjectValue value => value.OwnProperties.ToArray(),
                ListValue { IsExotic: true } value => value.ArrayOwnKeys(includeHidden: false).Select(key =>
                    new KeyValuePair<IValue, IValue>(key, value[key])).ToArray(),
                // As in JavaScript, an error's name, message and cause aren't enumerable.
                ErrorValue error => error.OwnProperties.ToArray(),
                ModuleNamespaceValue module => module.OwnProperties.ToArray(),
                ProxyValue proxy => proxy.OwnProperties.ToArray(),
                // A function's own properties are its static fields and anything assigned to it.
                FunctionValue function => function.OwnProperties.ToArray(),
                // A Map's entries and a Set's values aren't properties, so, as in JavaScript, there are none to list.
                MapValue or SetValue => Array.Empty<KeyValuePair<IValue, IValue>>(),
                // A typed array's own properties are its elements.
                TypedArrayValue typed => Enumerable.Range(0, typed.Length)
                    .Select(i => new KeyValuePair<IValue, IValue>(new StringValue(i.ToString(CultureInfo.InvariantCulture)), typed.GetElement(i))).ToArray(),
                _ => throw new Exception($"Object.{method} expects an object"),
            };
        }

        #endregion
    }
}

using System.Globalization;
using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Unicode;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    // The built-ins added to bring the library closer to JavaScript's. Each follows JavaScript's semantics unless noted.

    public static partial class ArrayMethods
    {
        private static IEnumerable<NativeFunction> AddedMethods() => new[]
        {
            // at(i): negative indexes count back from the end; out of range gives undefined.
            ArrayMethod("at", 1, (list, args) =>
            {
                long index = Arguments.IsMissing(args, 0) ? 0 : Arguments.Get(args, 0).AsLong();
                if (index < 0) index += list.Items.Count;
                return index >= 0 && index < list.Length ? list[(int)index] : UndefinedValue.Instance;
            }, At),
            ArrayMethod("flat", 0, (list, args) =>
            {
                double depth = Arguments.IsMissing(args, 0) ? 1 : Arguments.Get(args, 0).AsDouble();
                List<IValue> result = new List<IValue>();
                Flatten(list.Items, depth, result);
                return new ListValue(result);
            }, (array, args) => FlattenArray(array, args, map: false)),
            ArrayMethod("flatMap", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "flatMap");
                List<IValue> result = new List<IValue>();
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, mapped) =>
                {
                    if (mapped is ListValue inner) Flatten(inner.Items, 0, result);
                    else result.Add(mapped);
                    return true;
                });
                return new ListValue(result);
            }, (array, args) => FlattenArray(array, args, map: true)),
            ArrayMethod("findLast", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "findLast");
                int index = FindLast(list, callback, Arguments.Get(args, 1));
                return index < 0 ? UndefinedValue.Instance : list[index];
            }, (array, args) => VisitArray(array, args, "findLast")),
            ArrayMethod("findLastIndex", 1, (list, args) => new IntegerValue(FindLast(list, Arguments.Function(args, 0, "findLastIndex"), Arguments.Get(args, 1))),
                (array, args) => VisitArray(array, args, "findLastIndex")),
            ArrayMethod("fill", 1, (list, args) =>
            {
                int start = Arguments.Position(args, 1, list.Items.Count, 0);
                int end = Arguments.Position(args, 2, list.Items.Count, list.Items.Count);
                list.CheckChange(adds: false, removes: false, writes: end > start);
                for (int i = start; i < end; i++) list.Items[i] = Arguments.Get(args, 0);
                return list;
            }, Fill),
            ArrayMethod("copyWithin", 2, (list, args) =>
            {
                int count = list.Items.Count;
                int target = Arguments.Position(args, 0, count, 0);
                int start = Arguments.Position(args, 1, count, 0);
                int end = Arguments.Position(args, 2, count, count);
                IValue[] copied = list.Items.Skip(start).Take(Math.Max(0, Math.Min(end - start, count - target))).ToArray();
                list.CheckChange(adds: false, removes: false, writes: copied.Length > 0);
                for (int i = 0; i < copied.Length; i++) list.Items[target + i] = copied[i];
                return list;
            }, CopyWithin),
            ArrayMethod("reduceRight", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "reduceRight");
                int start = list.Items.Count - 1;
                IValue accumulator;
                if (args.Count > 1)
                {
                    accumulator = args[1];
                }
                else
                {
                    while (start >= 0 && !list.HasProperty(start)) start--;
                    if (start < 0) throw new ScriptException(new ErrorValue("TypeError", "reduceRight of an empty list with no initial value"));
                    accumulator = list[start--];
                }
                for (int i = start; i >= 0; i--)
                    if (list.HasProperty(i))
                        accumulator = callback.Call(UndefinedValue.Instance, new[] { accumulator, list[i], new IntegerValue(i), list });
                return accumulator;
            }, (array, args) => Reduce(array, args, backwards: true)),

            // Copying versions of reverse, sort and splice, and with(i, value), which leave the list alone.
            ArrayMethod("toReversed", 0, (list, args) => new ListValue(Enumerable.Reverse(list.Iterate())),
                (array, args) => CopyArray(array, args, "toReversed")),
            ArrayMethod("toSorted", 1, (list, args) =>
            {
                ListValue copy = new ListValue(list.Iterate());
                return ((IFunction)Get("sort")).Call(copy, args);
            }, (array, args) => CopyArray(array, args, "toSorted")),
            ArrayMethod("toSpliced", 2, (list, args) =>
            {
                ListValue copy = new ListValue(list.Iterate());
                ((IFunction)Get("splice")).Call(copy, args);
                return copy;
            }, (array, args) => CopyArray(array, args, "toSpliced")),
            ArrayMethod("with", 2, (list, args) =>
            {
                long index = Arguments.Get(args, 0).AsLong();
                if (index < 0) index += list.Items.Count;
                if (index < 0 || index >= list.Items.Count)
                    throw new ScriptException(new ErrorValue("RangeError", $"Invalid index : {Arguments.Get(args, 0).AsString()}"));
                List<IValue> copy = list.Iterate().ToList();
                copy[(int)index] = Arguments.Get(args, 1);
                return new ListValue(copy);
            }, (array, args) => CopyArray(array, args, "with")),

            // As in JavaScript, a list as text is its items joined with commas: [1, [2, 3]] + "" is "1,2,3".
            ArrayMethod("toString", 0, (list, args) => ((IFunction)Get("join")).Call(list, []),
                (receiver, _) => Read(receiver, new StringValue("join")) is IFunction join
                    ? join.Call(receiver, [])
                    : new StringValue($"[object {PrototypeMethods.Tag(receiver)}]")),
            ArrayMethod("toLocaleString", 0, (list, args) => ((IFunction)Get("join")).Call(list, []),
                (receiver, args) => LocaleString(receiver, ReadLength(receiver), args)),

            // Iterators over the indexes, the items, and [index, item] pairs.
            ArrayMethod("keys", 0, (list, _) => new IteratorValue(Enumerable.Range(0, list.Items.Count).Select(i => (IValue)new IntegerValue(i))),
                (receiver, _) => CreateArrayIterator(receiver, ArrayIteration.Keys)),
            new NativeFunction("values", (receiver, _) => Realm.Current.IsStandards
                ? CreateArrayIterator(receiver, ArrayIteration.Values)
                : new IteratorValue(ArrayItems(Conversions.ToObject(receiver)))),
            ArrayMethod("entries", 0, (list, _) => new IteratorValue(list.Iterate().Select((item, i) => (IValue)new ListValue(new[] { new IntegerValue(i), item }))),
                (receiver, _) => CreateArrayIterator(receiver, ArrayIteration.Entries)),
        };

        internal enum ArrayIteration { Keys, Values, Entries }

        private static IEnumerable<IValue> ArrayItems(IValue receiver)
        {
            if (receiver is ListValue list)
            {
                foreach (IValue item in list.Iterate()) yield return item;
            }
            else
            {
                for (long index = 0; index < ReadLength(receiver); index++)
                    yield return Read(receiver, ElementKey(index));
            }
        }

        internal static IteratorValue CreateArrayIterator(IValue receiver, ArrayIteration mode)
        {
            IValue array = Conversions.ToObject(receiver);
            long index = 0;
            return new IteratorValue(() =>
            {
                long length;
                if (array is TypedArrayValue typed)
                {
                    typed.Validate();
                    length = typed.Length;
                }
                else length = ReadLength(array);
                if (index >= length) return null;
                long current = index++;
                IValue key = new IntegerValue(current);
                if (mode == ArrayIteration.Keys) return key;
                IValue value = Read(array, ElementKey(current));
                return mode == ArrayIteration.Entries ? new ListValue([key, value]) : value;
            }, IteratorKind.Array);
        }

        private static void Flatten(IEnumerable<IValue> items, double depth, List<IValue> result)
        {
            foreach (IValue item in items)
            {
                if (ReferenceEquals(item, ListValue.Hole)) continue;
                if (item is ListValue inner && depth >= 1) Flatten(inner.Items, depth - 1, result);
                else result.Add(item);
            }
        }

        private static int FindLast(ListValue list, IFunction callback, IValue thisArg)
        {
            IValue[]? items = Realm.Current.IsStandards ? null : list.Items.ToArray();
            for (int i = list.Length - 1; i >= 0; i--)
                if (callback.Call(thisArg, new[] { items is null ? list[i] : items[i], new IntegerValue(i), list }).AsBool()) return i;
            return -1;
        }
    }

    public static partial class StringMethods
    {
        private static IEnumerable<NativeFunction> AddedMethods() => new[]
        {
            Method("at", (text, args) =>
            {
                long index = Arguments.IsMissing(args, 0) ? 0 : Arguments.Get(args, 0).AsLong();
                if (index < 0) index += text.Length;
                return index >= 0 && index < text.Length ? new StringValue(text[(int)index].ToString()) : UndefinedValue.Instance;
            }),
            // The UTF-16 code unit at an index, or NaN out of range.
            Method("charCodeAt", (text, args) =>
            {
                long index = Arguments.IsMissing(args, 0) ? 0 : Arguments.Get(args, 0).AsLong();
                return index >= 0 && index < text.Length ? new IntegerValue(text[(int)index]) : new NumberValue(double.NaN);
            }),
            // The whole code point starting at an index (both halves of a surrogate pair), or undefined out of range.
            Method("codePointAt", (text, args) =>
            {
                long index = Arguments.IsMissing(args, 0) ? 0 : Arguments.Get(args, 0).AsLong();
                if (index < 0 || index >= text.Length) return UndefinedValue.Instance;
                int i = (int)index;
                return new IntegerValue(char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])
                    ? char.ConvertToUtf32(text[i], text[i + 1])
                    : text[i]);
            }),
            // isWellFormed() / toWellFormed(): whether the text has no lone surrogates, and a copy with each replaced by U+FFFD.
            Method("isWellFormed", (text, args) => BooleanValue.From(!HasLoneSurrogate(text))),
            Method("toWellFormed", (text, args) => new StringValue(HasLoneSurrogate(text) ? WellFormed(text) : text)),
            Method("normalize", (text, args) => NormalizeText(text, Arguments.Text(args, 0, "NFC"))),
            // localeCompare(other, locales?, options?): compares as an Intl.Collator with those arguments would (en-US by default), giving -1, 0 or 1.
            Method("localeCompare", (text, args) => Realm.Current.IsStandards
                ? StandardsIntl.CompareStrings(text, Arguments.Get(args, 0).AsString(), Arguments.Get(args, 1), Arguments.Get(args, 2))
                : new IntegerValue(IntlMethods.Compare(text, Arguments.Text(args, 0, "undefined"),
                    IntlMethods.ReadCollatorOptions(Arguments.Get(args, 1), Arguments.Get(args, 2))))),
            Method("toLocaleLowerCase", (text, args) => ChangeLocaleCase(text, Arguments.Get(args, 0), upper: false)),
            Method("toLocaleUpperCase", (text, args) => ChangeLocaleCase(text, Arguments.Get(args, 0), upper: true)),
            Method("toString", (text, args) => new StringValue(text)),
            Method("valueOf", (text, args) => new StringValue(text)),
        };

        private static StringValue NormalizeText(string text, string option)
        {
            NormalizationForm form = option switch
            {
                "NFC" => NormalizationForm.FormC,
                "NFD" => NormalizationForm.FormD,
                "NFKC" => NormalizationForm.FormKC,
                "NFKD" => NormalizationForm.FormKD,
                _ => throw new ScriptException(new ErrorValue("RangeError", $"The normalization form should be one of NFC, NFD, NFKC, NFKD, not {option}")),
            };
            return new StringValue(Realm.Current.IsStandards ? UnicodeText.Normalize(text, form) : text.Normalize(form));
        }

        private static StringValue ChangeLocaleCase(string text, IValue locales, bool upper)
        {
            IReadOnlyList<IntlLocaleId> requested = IntlLocaleId.CanonicalizeList(locales);
            if (Realm.Current.IsStandards)
            {
                string language = requested.FirstOrDefault()?.Language ?? IntlLocaleId.Parse(IntlMethods.DefaultLocale).Language;
                return new StringValue(UnicodeText.ChangeCase(text, upper, language));
            }
            TextInfo casing = IntlLocaleId.Culture(requested).TextInfo;
            return new StringValue(upper ? casing.ToUpper(text) : casing.ToLower(text));
        }

        private static bool HasLoneSurrogate(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
                else if (char.IsSurrogate(text[i])) return true;
            }
            return false;
        }

        private static string WellFormed(string text)
        {
            char[] result = text.ToCharArray();
            for (int i = 0; i < result.Length; i++)
            {
                if (char.IsHighSurrogate(result[i]) && i + 1 < result.Length && char.IsLowSurrogate(result[i + 1])) i++;
                else if (char.IsSurrogate(result[i])) result[i] = '�';
            }
            return new string(result);
        }
    }

    public static partial class NumberMethods
    {
        private static IEnumerable<NativeFunction> AddedMethods() => new[]
        {
            // toLocaleString(locales?, options?): formats as an Intl.NumberFormat with those arguments would (en-US by default).
            Method("toLocaleString", (number, args) => Realm.Current.IsStandards
                ? StandardsIntl.NumberToLocaleString(number, Arguments.Get(args, 0), Arguments.Get(args, 1))
                : new StringValue(IntlMethods.FormatNumber(number,
                    IntlMethods.ReadNumberOptions(Arguments.Get(args, 0), Arguments.Get(args, 1))))),
            // toExponential(digits?): one digit before the point and `digits` after, as many as needed if left out.
            Method("toExponential", (number, args) =>
            {
                if (Realm.Current.IsStandards) return StandardDecimal(number.AsDouble(), Arguments.Get(args, 0), exponential: true);
                double value = number.AsDouble();
                if (!double.IsFinite(value)) return new StringValue(number.AsString());
                if (Arguments.IsMissing(args, 0))
                    return new StringValue(value.ToString("0.################e+0", CultureInfo.InvariantCulture));
                int digits = Arguments.Integer(args, 0, 0);
                if (digits < 0 || digits > 100) throw new ScriptException(new ErrorValue("RangeError", "toExponential() argument must be between 0 and 100"));
                return new StringValue(value.ToString((digits == 0 ? "0" : "0." + new string('0', digits)) + "e+0", CultureInfo.InvariantCulture));
            }),
            // toPrecision(digits?): that many significant digits, in exponential notation if the number is very large
            // or small for them, as in JavaScript.
            Method("toPrecision", (number, args) =>
            {
                if (Realm.Current.IsStandards) return StandardDecimal(number.AsDouble(), Arguments.Get(args, 0), exponential: false);
                if (Arguments.IsMissing(args, 0)) return new StringValue(number.AsString());
                double value = number.AsDouble();
                if (!double.IsFinite(value)) return new StringValue(number.AsString());
                int precision = Arguments.Integer(args, 0, 0);
                if (precision < 1 || precision > 100) throw new ScriptException(new ErrorValue("RangeError", "toPrecision() argument must be between 1 and 100"));

                // Rounding to the significant digits first gives the exponent, which decides the notation.
                string scientific = value.ToString("E" + (precision - 1), CultureInfo.InvariantCulture);
                int exponent = int.Parse(scientific[(scientific.IndexOf('E') + 1)..], CultureInfo.InvariantCulture);
                if (value != 0 && (exponent < -6 || exponent >= precision))
                {
                    string mantissa = scientific[..scientific.IndexOf('E')];
                    return new StringValue($"{mantissa}e{(exponent < 0 ? "-" : "+")}{Math.Abs(exponent)}");
                }
                return new StringValue(value.ToString("F" + Math.Max(0, precision - 1 - (value == 0 ? 0 : exponent)), CultureInfo.InvariantCulture));
            }),
            Method("valueOf", (number, args) => number),
        };
    }

    public static partial class CollectionMethods
    {
        /// <summary><c>Map.groupBy(items, callback)</c>: a Map from each key the callback gives to a list of the items that gave it.</summary>
        private static IEnumerable<KeyValuePair<string, IValue>> MapStatics() => new[]
        {
            new KeyValuePair<string, IValue>("groupBy", new NativeFunction("groupBy", (thisValue, args) =>
            {
                MapValue groups = new MapValue();
                foreach ((IValue key, IValue item) in Globals.Group(args, "Map.groupBy"))
                {
                    if (!groups.Entries.TryGetValue(key, out IValue? existing) || existing is not ListValue group) groups.Entries[key] = group = new ListValue(new List<IValue>());
                    group.Items.Add(item);
                }
                return groups;
            })),
        };

        /// <summary>Set algebra: each takes another Set and gives a new Set or a boolean, keeping this Set's order first.</summary>
        private static IEnumerable<NativeFunction> AddedSetMethods() => new[]
        {
            SetMethod("union", (set, args) => new SetValue(set.Items.Concat(Other(args, "union").Items))),
            SetMethod("intersection", (set, args) => { SetValue other = Other(args, "intersection"); return new SetValue(set.Items.Where(other.Contains)); }),
            SetMethod("difference", (set, args) => { SetValue other = Other(args, "difference"); return new SetValue(set.Items.Where(item => !other.Contains(item))); }),
            SetMethod("symmetricDifference", (set, args) =>
            {
                SetValue other = Other(args, "symmetricDifference");
                return new SetValue(set.Items.Where(item => !other.Contains(item)).Concat(other.Items.Where(item => !set.Contains(item))));
            }),
            SetMethod("isSubsetOf", (set, args) => { SetValue other = Other(args, "isSubsetOf"); return BooleanValue.From(set.Items.All(other.Contains)); }),
            SetMethod("isSupersetOf", (set, args) => BooleanValue.From(Other(args, "isSupersetOf").Items.All(set.Contains))),
            SetMethod("isDisjointFrom", (set, args) => { SetValue other = Other(args, "isDisjointFrom"); return BooleanValue.From(!set.Items.Any(other.Contains)); }),
        };

        private static SetValue Other(IReadOnlyList<IValue> args, string method) =>
            Arguments.Get(args, 0) as SetValue
            ?? throw new ScriptException(new ErrorValue("TypeError", $"{method} expects a Set, not {ValueFormatter.FormatNested(Arguments.Get(args, 0))}"));
    }

    public static partial class Globals
    {
        /// <summary>
        /// <c>Array(...)</c>, with or without <c>new</c>: <c>Array(3)</c> is a list of three <c>undefined</c>s, and
        /// <c>Array(1, 2)</c> is <c>[1, 2]</c>. <c>Array.isArray</c>, <c>Array.from</c> and <c>Array.of</c> are on it, and
        /// <c>x instanceof Array</c> tells whether <c>x</c> is a list.
        /// </summary>
        /// <remarks>
        /// Made when the globals are, rather than kept in a field of its own: static fields in different files of a
        /// partial class are initialised in no fixed order, so the globals could find such a field still null.
        /// </remarks>
        private static NativeFunction ArrayConstructor => CreateArray();

        private static NativeFunction CreateArray() => new NativeFunction("Array", (thisValue, args) =>
        {
            if (args.Count == 1 && args[0] is IntegerValue or NumberValue)
            {
                double length = args[0].AsDouble();
                if (length < 0 || length != Math.Floor(length) || length > (Realm.Current.IsStandards ? uint.MaxValue : int.MaxValue))
                    throw new ScriptException(new ErrorValue("RangeError", "Invalid array length"));
                return Realm.Current.IsStandards ? ListValue.CreateSparse((uint)length) :
                    new ListValue(Enumerable.Repeat<IValue>(UndefinedValue.Instance, (int)length));
            }
            return new ListValue(args.ToList());
        }, new[]
        {
            Member("isArray", 1, args => BooleanValue.From(IsArray(Arguments.Get(args, 0)))),
            new KeyValuePair<string, IValue>("of", new NativeFunction("of", (receiver, args) => Realm.Current.IsStandards
                ? ArrayMethods.Of(receiver, args) : new ListValue(args.ToList()))),
            new KeyValuePair<string, IValue>("fromAsync", new NativeFunction("fromAsync", (receiver, args) => Realm.Current.IsStandards
                ? ArrayMethods.FromAsync(receiver, args) : IteratorHelpers.FromAsync(args)) { Arity = 1 }),
            // Array.from(iterable or array-like, mapFn?): an array-like is anything with a length.
            new KeyValuePair<string, IValue>("from", new NativeFunction("from", (receiver, args) =>
            {
                if (Realm.Current.IsStandards) return ArrayMethods.From(receiver, args);
                IValue source = Arguments.Get(args, 0);
                IFunction? map = Arguments.IsMissing(args, 1) ? null : Arguments.Function(args, 1, "Array.from");
                IEnumerable<IValue> items = Iteration.IsIterable(source)
                    ? Iteration.Values(source, ValueFormatter.FormatNested(source))
                    : Operations.IsNullish(source)
                        ? throw new ScriptException(new ErrorValue("TypeError", $"{source} is not iterable"))
                        : ArrayLike(source);
                return new ListValue(map is null
                    ? items.ToList()
                    : items.Select((item, index) => map.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index) })).ToList());
            }) { Arity = 1 }),
        }) { InstanceTest = value => value is ListValue, PrototypeObject = () => Realm.Current.ArrayIntrinsicPrototype, Arity = 1 };

        internal static bool IsArray(IValue value)
        {
            if (Realm.Current.IsStandards)
                while (value is ProxyValue proxy) value = proxy.Target;
            return value is ListValue;
        }

        /// <summary><c>Boolean(value)</c>: whether the value is truthy. <c>Boolean.prototype</c> has <c>toString</c> and <c>valueOf</c>.</summary>
        private static NativeFunction CreateBoolean() => new NativeFunction("Boolean", (thisValue, args) => BooleanValue.From(Arguments.Get(args, 0).AsBool()))
        {
            Arity = 1,
            PrototypeObject = () => Realm.Current.BooleanPrototype,
            InstanceTest = value => value is PrimitiveObject { Value: BooleanValue },
        };

        /// <summary>
        /// <c>Function</c>: <c>Function.prototype</c> is what every function inherits (<c>call</c>, <c>apply</c>,
        /// <c>bind</c>), and <c>f instanceof Function</c> tells whether <c>f</c> is a function.
        /// </summary>
        private static NativeFunction CreateFunction() => new NativeFunction("Function", (thisValue, args) => Evaluation.NewFunction(args))
        {
            PrototypeObject = () => Realm.Current.FunctionPrototype,
            InstanceTest = value => value is IFunction,
        };

        /// <summary>
        /// <c>x instanceof Object</c>: true for anything that's an object rather than a primitive, unless it's an object
        /// whose prototype chain doesn't reach <c>Object.prototype</c> (one made by <c>Object.create(null)</c>).
        /// </summary>
        private static bool IsObjectInstance(IValue value)
        {
            if (value is not ObjectValue obj) return PropertyAccess.IsObject(value);
            for (IValue current = obj.Prototype; current is ObjectValue owner; current = owner.Prototype)
                if (ReferenceEquals(owner, Realm.Current.ObjectPrototype)) return true;
            return false;
        }

        private static IValue NumberFromBigInt(BigIntValue big) => Realm.Current.IsStandards
            ? Operations.FromDouble(NumberValue.RoundBinaryInteger(big.Value))
            : (double)big.Value is double value && value == Math.Floor(value) && Math.Abs(value) < 9e15
                ? new IntegerValue((long)value) : new NumberValue((double)big.Value);

        private static IEnumerable<IValue> ArrayLike(IValue source)
        {
            double length = source[new StringValue("length")].AsDouble();
            long count = double.IsFinite(length) && length > 0 ? (long)Math.Min(length, int.MaxValue) : 0;
            for (long i = 0; i < count; i++) yield return source[new IntegerValue(i)];
        }

        private static IEnumerable<KeyValuePair<string, IValue>> AddedString() => new[]
        {
            Member("fromCharCode", 1, args => new StringValue(new string(args.Select(code => (char)(ushort)ToInt32(code)).ToArray()))),
            Member("fromCodePoint", 1, args => new StringValue(string.Concat(args.Select(code =>
            {
                IValue numeric = Operations.ToArithmetic(code);
                double point = numeric.AsDouble();
                if (point < 0 || point > 0x10FFFF || point != Math.Floor(point))
                    throw new ScriptException(new ErrorValue("RangeError", $"Invalid code point {numeric.AsString()}"));
                return point <= 0xFFFF ? ((char)point).ToString() : char.ConvertFromUtf32((int)point);
            })))),
        };

        private static IEnumerable<KeyValuePair<string, IValue>> AddedMath() => new[]
        {
            MathFunction("log1p", StandardsMath.LogOnePlus),
            MathFunction("expm1", StandardsMath.ExpMinusOne), MathFunction("sinh", Math.Sinh), MathFunction("cosh", Math.Cosh),
            MathFunction("tanh", Math.Tanh), MathFunction("asinh", Math.Asinh), MathFunction("acosh", Math.Acosh),
            MathFunction("atanh", Math.Atanh), MathFunction("fround", x => (double)(float)x),
            Member("clz32", 1, args => new IntegerValue(System.Numerics.BitOperations.LeadingZeroCount((uint)ToInt32(Arguments.Get(args, 0))))),
            Member("imul", 2, args => new IntegerValue(unchecked(ToInt32(Arguments.Get(args, 0)) * ToInt32(Arguments.Get(args, 1))))),
            Constant("LN2", new NumberValue(Math.Log(2))), Constant("LN10", new NumberValue(Math.Log(10))),
            Constant("LOG2E", new NumberValue(1 / Math.Log(2))), Constant("LOG10E", new NumberValue(1 / Math.Log(10))),
            Constant("SQRT2", new NumberValue(Math.Sqrt(2))), Constant("SQRT1_2", new NumberValue(Math.Sqrt(0.5))),
        };

        private static KeyValuePair<string, IValue> MathFunction(string name, Func<double, double> function) =>
            Member(name, 1, args => new NumberValue(function(Number(args, 0))));

        /// <summary>A number as a 32-bit integer, as JavaScript's bitwise operators see it.</summary>
        private static int ToInt32(IValue value)
        {
            if (Realm.Current.IsStandards) return Operations.ToInt32(value);
            double number = value.AsDouble();
            return double.IsFinite(number) ? unchecked((int)(long)Math.Truncate(number % 4294967296.0)) : 0;
        }

        private static IEnumerable<KeyValuePair<string, IValue>> AddedNumber() => new[]
        {
            Member("isSafeInteger", 1, args => BooleanValue.From(Arguments.Get(args, 0) switch
            {
                IntegerValue integer => integer.Value is >= -9007199254740991 and <= 9007199254740991,
                NumberValue number => double.IsFinite(number.Value) && number.Value == Math.Floor(number.Value) && Math.Abs(number.Value) <= 9007199254740991,
                _ => false,
            })),
            Constant("MAX_VALUE", new NumberValue(double.MaxValue)),
            Constant("MIN_VALUE", new NumberValue(double.Epsilon)),
        };

        private static IEnumerable<KeyValuePair<string, IValue>> AddedObject() => new[]
        {
            Member("freeze", 1, args => Lock(Arguments.Get(args, 0), ListIntegrity.Frozen)),
            Member("seal", 1, args => Lock(Arguments.Get(args, 0), ListIntegrity.Sealed)),
            Member("preventExtensions", 1, args =>
            {
                IValue target = Arguments.Get(args, 0);
                if (!ObjectOperations.PreventExtensions(target))
                    throw new ScriptException(new ErrorValue("TypeError", "'preventExtensions' on proxy: trap returned falsish"));
                return target;
            }),
            // As in JavaScript, values that aren't objects count as frozen and sealed, and not extensible.
            Member("isFrozen", 1, args => BooleanValue.From(Realm.Current.IsStandards
                ? ObjectOperations.TestIntegrityLevel(Arguments.Get(args, 0), ListIntegrity.Frozen)
                : Arguments.Get(args, 0) switch
            {
                ListValue list => list.Integrity == ListIntegrity.Frozen,
                IValue value => Store(value)?.IsFrozen ?? !IsObjectLike(value),
            })),
            Member("isSealed", 1, args => BooleanValue.From(Realm.Current.IsStandards
                ? ObjectOperations.TestIntegrityLevel(Arguments.Get(args, 0), ListIntegrity.Sealed)
                : Arguments.Get(args, 0) switch
            {
                ListValue list => list.Integrity >= ListIntegrity.Sealed,
                IValue value => Store(value)?.IsSealed ?? !IsObjectLike(value),
            })),
            Member("isExtensible", 1, args => BooleanValue.From(ObjectOperations.IsExtensible(Arguments.Get(args, 0)))),
            Member("defineProperty", 3, args =>
            {
                IValue target = Arguments.Get(args, 0);
                IValue key = Arguments.Get(args, 1);
                if (Realm.Current.IsStandards)
                {
                    if (!PropertyAccess.IsObject(target))
                        throw new ScriptException(new ErrorValue("TypeError", "Object.defineProperty called on non-object"));
                    key = ObjectOperations.ToPropertyKey(key);
                }
                if (!ObjectOperations.Define(target, key, Arguments.Get(args, 2)))
                    throw new ScriptException(new ErrorValue("TypeError", $"'defineProperty' on proxy: trap returned falsish for property '{ValueFormatter.FormatKey(Arguments.Get(args, 1))}'"));
                return target;
            }),
            Member("defineProperties", 2, args =>
            {
                IValue target = Arguments.Get(args, 0);
                if (Realm.Current.IsStandards) return ObjectOperations.DefineProperties(target, Arguments.Get(args, 1));
                if (!IsObjectLike(target)) throw new ScriptException(new ErrorValue("TypeError", "Object.defineProperties called on non-object"));
                if (Arguments.Get(args, 1) is ObjectValue descriptors)
                    foreach (KeyValuePair<IValue, IValue> property in descriptors.OwnProperties.ToArray())
                        if (!ObjectOperations.Define(target, property.Key, property.Value))
                            throw new ScriptException(new ErrorValue("TypeError", $"'defineProperty' on proxy: trap returned falsish for property '{ValueFormatter.FormatKey(property.Key)}'"));
                return target;
            }),
            Member("getOwnPropertyDescriptor", 2, args => Realm.Current.IsStandards
                ? ObjectOperations.Describe(Conversions.ToObject(Arguments.Get(args, 0)), ObjectOperations.ToPropertyKey(Arguments.Get(args, 1)))
                : ObjectOperations.Describe(Arguments.Get(args, 0), Arguments.Get(args, 1))),
            Member("getOwnPropertyDescriptors", 1, args =>
            {
                ObjectValue result = Realm.NewObject();
                IValue source = Arguments.Get(args, 0);
                if (Realm.Current.IsStandards) source = Conversions.ToObject(source);
                IEnumerable<IValue> keys = Realm.Current.IsStandards ? Reflection.OwnKeys(source, includeHidden: true) : source switch
                {
                    ProxyValue proxy => proxy.OwnKeys(includeHidden: true),
                    ListValue { IsExotic: true } list => list.ArrayOwnKeys(includeHidden: true),
                    ListValue list => list.OwnIndices.Select(i => (IValue)new StringValue(i.ToString(CultureInfo.InvariantCulture))).Append(new StringValue("length")),
                    _ => Store(source)?.AllOwnKeys.Select(key => key.Key) ?? Enumerable.Empty<IValue>(),
                };
                foreach (IValue key in keys.ToArray())
                    if (ObjectOperations.Describe(source, key) is ObjectValue descriptor) result[key] = descriptor;
                return result;
            }),
            // Every own string key, enumerable or not.
            Member("getOwnPropertyNames", 1, args => new ListValue(Realm.Current.IsStandards
                ? Reflection.OwnKeys(Conversions.ToObject(Arguments.Get(args, 0)), includeHidden: true).Where(key => key is StringValue)
                : Arguments.Get(args, 0) switch
            {
                ObjectValue obj => obj.AllOwnKeys.Select(key => key.Key).Where(key => key is not SymbolValue).ToList(),
                FunctionValue function => function.OwnPropertyStore.AllOwnKeys.Select(key => key.Key).Where(key => key is not SymbolValue).ToList(),
                ListValue { IsExotic: true } list => list.ArrayOwnKeys(includeHidden: true).Where(key => key is StringValue).ToList(),
                ListValue list => list.OwnIndices.Select(i => (IValue)new StringValue(i.ToString(CultureInfo.InvariantCulture)))
                    .Append(new StringValue("length")).ToList(),
                _ => new List<IValue>(),
            })),
            Member("is", 2, args => BooleanValue.From(Operations.SameValue(Arguments.Get(args, 0), Arguments.Get(args, 1)))),
            Member("setPrototypeOf", 2, args =>
            {
                IValue prototype = Arguments.Get(args, 1);
                if (prototype is not NullValue && !PropertyAccess.IsObject(prototype))
                    throw new ScriptException(new ErrorValue("TypeError", $"Object prototype may only be an Object or null: {ValueFormatter.FormatNested(prototype)}"));
                if (!ObjectOperations.SetPrototype(Arguments.Get(args, 0), prototype, throwing: true))
                    throw new ScriptException(new ErrorValue("TypeError", "'setPrototypeOf' on proxy: trap returned falsish"));
                return Arguments.Get(args, 0);
            }),
            // Object.groupBy(items, callback): an object from each key the callback gives to a list of the items that gave it.
            Member("groupBy", 2, args =>
            {
                ObjectValue groups = new ObjectValue(UndefinedValue.Instance);
                foreach ((IValue key, IValue item) in Group(args, "Object.groupBy", propertyKey: true))
                {
                    IValue name = key is SymbolValue ? key : new StringValue(key.AsString());
                    if (groups[name] is not ListValue group) groups[name] = group = new ListValue(new List<IValue>());
                    group.Items.Add(item);
                }
                return groups;
            }),
        };

        /// <summary>Each item of the first argument with the key the callback (the second) gives it, for the groupBy functions.</summary>
        internal static IEnumerable<(IValue Key, IValue Item)> Group(IReadOnlyList<IValue> args, string method, bool propertyKey = false)
        {
            IValue items = Arguments.Get(args, 0);
            if (Realm.Current.IsStandards)
            {
                if (Operations.IsNullish(items)) throw EnvironmentRecord.Error("TypeError", "Expected an iterable");
                IFunction groupBy = Arguments.Function(args, 1, method);
                IteratorRecord iterator = IteratorRecord.Open(items);
                for (long position = 0; ; position++)
                {
                    IValue key = UndefinedValue.Instance;
                    IValue item = UndefinedValue.Instance;
                    ScriptException? thrown = null;
                    try
                    {
                        if (position == 9_007_199_254_740_991L)
                            throw EnvironmentRecord.Error("TypeError", "Too many items to group");
                        if (!iterator.TryStep(out item)) yield break;
                        key = groupBy.Call(UndefinedValue.Instance, [item, new IntegerValue(position)]);
                        if (propertyKey) key = ObjectOperations.ToPropertyKey(key);
                    }
                    catch (ScriptException error) { thrown = error; }
                    if (thrown is not null) throw iterator.CloseAndRethrow(thrown);
                    yield return (key, item);
                }
            }
            IFunction callback = Arguments.Function(args, 1, method);
            int index = 0;
            foreach (IValue item in Iteration.Values(items, ValueFormatter.FormatNested(items), $"grouped by {method}").ToArray())
                yield return (callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) }), item);
        }

        /// <summary>Where a value's own properties live, for the functions that change their attributes: an object's, or a function's.</summary>
        private static ObjectValue? Store(IValue value) => ObjectOperations.Store(value);

        /// <summary><c>Object.freeze</c> and <c>Object.seal</c>, for objects, functions' own properties and lists.</summary>
        private static IValue Lock(IValue value, ListIntegrity level)
        {
            if (Realm.Current.IsStandards)
            {
                ObjectOperations.SetIntegrityLevel(value, level);
                return value;
            }
            if (value is ListValue list)
            {
                if (list.Integrity < level) list.Integrity = level;
            }
            else if (Store(value) is ObjectValue store)
            {
                if (level == ListIntegrity.Frozen) store.Freeze();
                else store.Seal();
            }
            return value;
        }

        private static bool IsObjectLike(IValue value) => PropertyAccess.IsObject(value);
    }
}

using System.Globalization;
using System.Text;
using Mellow.Script.Operators;
using Mellow.Script.Values;

namespace Mellow.Script.Builtins
{
    // The built-ins added to bring the library closer to JavaScript's. Each follows JavaScript's semantics unless noted.

    public static partial class ArrayMethods
    {
        private static IEnumerable<NativeFunction> AddedMethods() => new[]
        {
            // at(i): negative indexes count back from the end; out of range gives undefined.
            Method("at", (list, args) =>
            {
                long index = Arguments.IsMissing(args, 0) ? 0 : Arguments.Get(args, 0).AsLong();
                if (index < 0) index += list.Items.Count;
                return index >= 0 && index < list.Items.Count ? list.Items[(int)index] : UndefinedValue.Instance;
            }),
            Method("flat", (list, args) =>
            {
                double depth = Arguments.IsMissing(args, 0) ? 1 : Arguments.Get(args, 0).AsDouble();
                List<IValue> result = new List<IValue>();
                Flatten(list.Items, depth, result);
                return new ListValue(result);
            }),
            Method("flatMap", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "flatMap");
                List<IValue> result = new List<IValue>();
                ForEach(list, callback, (item, mapped) =>
                {
                    if (mapped is ListValue inner) result.AddRange(inner.Items);
                    else result.Add(mapped);
                    return true;
                });
                return new ListValue(result);
            }),
            Method("findLast", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "findLast");
                int index = FindLast(list, callback);
                return index < 0 ? UndefinedValue.Instance : list.Items[index];
            }),
            Method("findLastIndex", (list, args) => new IntegerValue(FindLast(list, Arguments.Function(args, 0, "findLastIndex")))),
            Method("fill", (list, args) =>
            {
                int start = Arguments.Position(args, 1, list.Items.Count, 0);
                int end = Arguments.Position(args, 2, list.Items.Count, list.Items.Count);
                for (int i = start; i < end; i++) list.Items[i] = Arguments.Get(args, 0);
                return list;
            }),
            Method("copyWithin", (list, args) =>
            {
                int count = list.Items.Count;
                int target = Arguments.Position(args, 0, count, 0);
                int start = Arguments.Position(args, 1, count, 0);
                int end = Arguments.Position(args, 2, count, count);
                IValue[] copied = list.Items.Skip(start).Take(Math.Max(0, Math.Min(end - start, count - target))).ToArray();
                for (int i = 0; i < copied.Length; i++) list.Items[target + i] = copied[i];
                return list;
            }),
            Method("reduceRight", (list, args) =>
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
                    if (list.Items.Count == 0) throw new ScriptException(new ErrorValue("TypeError", "reduceRight of an empty list with no initial value"));
                    accumulator = list.Items[start--];
                }
                for (int i = start; i >= 0; i--)
                    accumulator = callback.Call(UndefinedValue.Instance, new[] { accumulator, list.Items[i], new IntegerValue(i), list });
                return accumulator;
            }),

            // Copying versions of reverse, sort and splice, and with(i, value), which leave the list alone.
            Method("toReversed", (list, args) => new ListValue(Enumerable.Reverse(list.Items).ToList())),
            Method("toSorted", (list, args) =>
            {
                ListValue copy = new ListValue(list.Items.ToList());
                return ((IFunction)Get("sort")).Call(copy, args);
            }),
            Method("toSpliced", (list, args) =>
            {
                ListValue copy = new ListValue(list.Items.ToList());
                ((IFunction)Get("splice")).Call(copy, args);
                return copy;
            }),
            Method("with", (list, args) =>
            {
                long index = Arguments.Get(args, 0).AsLong();
                if (index < 0) index += list.Items.Count;
                if (index < 0 || index >= list.Items.Count)
                    throw new ScriptException(new ErrorValue("RangeError", $"Invalid index : {Arguments.Get(args, 0).AsString()}"));
                List<IValue> copy = list.Items.ToList();
                copy[(int)index] = Arguments.Get(args, 1);
                return new ListValue(copy);
            }),

            // As in JavaScript, a list as text is its items joined with commas: [1, [2, 3]] + "" is "1,2,3".
            Method("toString", (list, args) => ((IFunction)Get("join")).Call(list, Array.Empty<IValue>())),
            Method("toLocaleString", (list, args) => ((IFunction)Get("join")).Call(list, Array.Empty<IValue>())),

            // Iterators over the indexes, the items, and [index, item] pairs.
            Method("keys", (list, args) => new IteratorValue(Enumerable.Range(0, list.Items.Count).Select(i => (IValue)new IntegerValue(i)))),
            Method("values", (list, args) => new IteratorValue(list.Iterate())),
            Method("entries", (list, args) => new IteratorValue(list.Iterate().Select((item, i) => (IValue)new ListValue(new[] { new IntegerValue(i), item })))),
        };

        private static void Flatten(IEnumerable<IValue> items, double depth, List<IValue> result)
        {
            foreach (IValue item in items)
            {
                if (item is ListValue inner && depth >= 1) Flatten(inner.Items, depth - 1, result);
                else result.Add(item);
            }
        }

        private static int FindLast(ListValue list, IFunction callback)
        {
            IValue[] items = list.Items.ToArray();
            for (int i = items.Length - 1; i >= 0; i--)
                if (callback.Call(UndefinedValue.Instance, new[] { items[i], new IntegerValue(i), list }).AsBool()) return i;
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
            Method("normalize", (text, args) => new StringValue(text.Normalize(Arguments.Text(args, 0, "NFC") switch
            {
                "NFC" => NormalizationForm.FormC,
                "NFD" => NormalizationForm.FormD,
                "NFKC" => NormalizationForm.FormKC,
                "NFKD" => NormalizationForm.FormKD,
                string form => throw new ScriptException(new ErrorValue("RangeError", $"The normalization form should be one of NFC, NFD, NFKC, NFKD, not {form}")),
            }))),
            // Compares using the invariant culture's rules (not the host's), giving -1, 0 or 1.
            Method("localeCompare", (text, args) =>
                new IntegerValue(Math.Sign(string.Compare(text, Arguments.Text(args, 0, "undefined"), CultureInfo.InvariantCulture, CompareOptions.None)))),
            Method("toString", (text, args) => new StringValue(text)),
            Method("valueOf", (text, args) => new StringValue(text)),
        };
    }

    public static partial class NumberMethods
    {
        private static IEnumerable<NativeFunction> AddedMethods() => new[]
        {
            // toExponential(digits?): one digit before the point and `digits` after, as many as needed if left out.
            Method("toExponential", (number, args) =>
            {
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
                if (length < 0 || length != Math.Floor(length) || length > int.MaxValue)
                    throw new ScriptException(new ErrorValue("RangeError", "Invalid array length"));
                return new ListValue(Enumerable.Repeat<IValue>(UndefinedValue.Instance, (int)length).ToList());
            }
            return new ListValue(args.ToList());
        }, new[]
        {
            Member("isArray", args => BooleanValue.From(Arguments.Get(args, 0) is ListValue)),
            Member("of", args => new ListValue(args.ToList())),
            // Array.from(iterable or array-like, mapFn?): an array-like is anything with a length.
            Member("from", args =>
            {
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
            }),
        }) { InstanceTest = value => value is ListValue, PrototypeObject = () => Realm.Current.ArrayPrototype };

        /// <summary><c>Boolean(value)</c>: whether the value is truthy. <c>Boolean.prototype</c> has <c>toString</c> and <c>valueOf</c>.</summary>
        private static NativeFunction CreateBoolean() => new NativeFunction("Boolean", (thisValue, args) => BooleanValue.From(Arguments.Get(args, 0).AsBool()))
        {
            PrototypeObject = () => Realm.Current.BooleanPrototype,
            InstanceTest = value => false,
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

        private static IValue NumberFromBigInt(BigIntValue big) => (double)big.Value is double value && value == Math.Floor(value) && Math.Abs(value) < 9e15
            ? new IntegerValue((long)value)
            : new NumberValue((double)big.Value);

        private static IEnumerable<IValue> ArrayLike(IValue source)
        {
            double length = source[new StringValue("length")].AsDouble();
            long count = double.IsFinite(length) && length > 0 ? (long)Math.Min(length, int.MaxValue) : 0;
            for (long i = 0; i < count; i++) yield return source[new IntegerValue(i)];
        }

        private static IEnumerable<KeyValuePair<string, IValue>> AddedString() => new[]
        {
            Member("fromCharCode", args => new StringValue(new string(args.Select(code => (char)(ushort)code.AsLong()).ToArray()))),
            Member("fromCodePoint", args => new StringValue(string.Concat(args.Select(code =>
            {
                double point = code.AsDouble();
                if (point < 0 || point > 0x10FFFF || point != Math.Floor(point))
                    throw new ScriptException(new ErrorValue("RangeError", $"Invalid code point {code.AsString()}"));
                return char.ConvertFromUtf32((int)point);
            })))),
        };

        private static IEnumerable<KeyValuePair<string, IValue>> AddedMath() => new[]
        {
            MathFunction("log1p", x => Math.Log(1 + x)),
            MathFunction("expm1", x => Math.Exp(x) - 1), MathFunction("sinh", Math.Sinh), MathFunction("cosh", Math.Cosh),
            MathFunction("tanh", Math.Tanh), MathFunction("asinh", Math.Asinh), MathFunction("acosh", Math.Acosh),
            MathFunction("atanh", Math.Atanh), MathFunction("fround", x => (double)(float)x),
            Member("clz32", args => new IntegerValue(System.Numerics.BitOperations.LeadingZeroCount((uint)ToInt32(Arguments.Get(args, 0))))),
            Member("imul", args => new IntegerValue(unchecked(ToInt32(Arguments.Get(args, 0)) * ToInt32(Arguments.Get(args, 1))))),
            Constant("LN2", new NumberValue(Math.Log(2))), Constant("LN10", new NumberValue(Math.Log(10))),
            Constant("LOG2E", new NumberValue(1 / Math.Log(2))), Constant("LOG10E", new NumberValue(1 / Math.Log(10))),
            Constant("SQRT2", new NumberValue(Math.Sqrt(2))), Constant("SQRT1_2", new NumberValue(Math.Sqrt(0.5))),
        };

        private static KeyValuePair<string, IValue> MathFunction(string name, Func<double, double> function) =>
            Member(name, args => new NumberValue(function(Arguments.Get(args, 0).AsDouble())));

        /// <summary>A number as a 32-bit integer, as JavaScript's bitwise operators see it.</summary>
        private static int ToInt32(IValue value)
        {
            double number = value.AsDouble();
            return double.IsFinite(number) ? unchecked((int)(long)Math.Truncate(number % 4294967296.0)) : 0;
        }

        private static IEnumerable<KeyValuePair<string, IValue>> AddedNumber() => new[]
        {
            Member("isSafeInteger", args => BooleanValue.From(Arguments.Get(args, 0) switch
            {
                IntegerValue integer => Math.Abs(integer.Value) <= 9007199254740991,
                NumberValue number => double.IsFinite(number.Value) && number.Value == Math.Floor(number.Value) && Math.Abs(number.Value) <= 9007199254740991,
                _ => false,
            })),
            Constant("MAX_VALUE", new NumberValue(double.MaxValue)),
            Constant("MIN_VALUE", new NumberValue(double.Epsilon)),
        };

        private static IEnumerable<KeyValuePair<string, IValue>> AddedObject() => new[]
        {
            Member("freeze", args => { (Store(Arguments.Get(args, 0)))?.Freeze(); return Arguments.Get(args, 0); }),
            Member("seal", args => { (Store(Arguments.Get(args, 0)))?.Seal(); return Arguments.Get(args, 0); }),
            Member("preventExtensions", args => { (Store(Arguments.Get(args, 0)))?.PreventExtensions(); return Arguments.Get(args, 0); }),
            // As in JavaScript, values that aren't objects count as frozen and sealed, and not extensible.
            Member("isFrozen", args => BooleanValue.From(Store(Arguments.Get(args, 0))?.IsFrozen ?? !IsObjectLike(Arguments.Get(args, 0)))),
            Member("isSealed", args => BooleanValue.From(Store(Arguments.Get(args, 0))?.IsSealed ?? !IsObjectLike(Arguments.Get(args, 0)))),
            Member("isExtensible", args => BooleanValue.From(Store(Arguments.Get(args, 0))?.IsExtensible ?? IsObjectLike(Arguments.Get(args, 0)))),
            Member("defineProperty", args =>
            {
                ObjectValue target = Store(Arguments.Get(args, 0))
                    ?? throw new ScriptException(new ErrorValue("TypeError", "Object.defineProperty called on non-object"));
                target.DefineProperty(Arguments.Get(args, 1), Arguments.Get(args, 2));
                return Arguments.Get(args, 0);
            }),
            Member("defineProperties", args =>
            {
                ObjectValue target = Store(Arguments.Get(args, 0))
                    ?? throw new ScriptException(new ErrorValue("TypeError", "Object.defineProperties called on non-object"));
                if (Arguments.Get(args, 1) is ObjectValue descriptors)
                    foreach (KeyValuePair<IValue, IValue> property in descriptors.OwnProperties.ToArray())
                        target.DefineProperty(property.Key, property.Value);
                return Arguments.Get(args, 0);
            }),
            Member("getOwnPropertyDescriptor", args => Store(Arguments.Get(args, 0))?.DescribeProperty(Arguments.Get(args, 1)) ?? UndefinedValue.Instance),
            Member("getOwnPropertyDescriptors", args =>
            {
                ObjectValue result = Realm.NewObject();
                if (Store(Arguments.Get(args, 0)) is ObjectValue source)
                    foreach ((IValue key, bool _) in source.AllOwnKeys.ToArray()) result[key] = source.DescribeProperty(key);
                return result;
            }),
            // Every own string key, enumerable or not.
            Member("getOwnPropertyNames", args => new ListValue(Arguments.Get(args, 0) switch
            {
                ObjectValue obj => obj.AllOwnKeys.Select(key => key.Key).Where(key => key is not SymbolValue).ToList(),
                FunctionValue function => function.OwnPropertyStore.AllOwnKeys.Select(key => key.Key).Where(key => key is not SymbolValue).ToList(),
                ListValue list => Enumerable.Range(0, list.Items.Count).Select(i => (IValue)new StringValue(i.ToString(CultureInfo.InvariantCulture)))
                    .Append(new StringValue("length")).ToList(),
                _ => new List<IValue>(),
            })),
            Member("is", args => BooleanValue.From(Operations.SameValue(Arguments.Get(args, 0), Arguments.Get(args, 1)))),
            Member("setPrototypeOf", args =>
            {
                IValue prototype = Arguments.Get(args, 1);
                if (prototype is not (ObjectValue or NullValue))
                    throw new ScriptException(new ErrorValue("TypeError", $"Object prototype may only be an Object or null: {ValueFormatter.FormatNested(prototype)}"));
                if (Arguments.Get(args, 0) is ObjectValue target)
                {
                    for (IValue current = prototype; current is ObjectValue ancestor; current = ancestor.Prototype)
                        if (ReferenceEquals(ancestor, target))
                            throw new ScriptException(new ErrorValue("TypeError", "Cyclic __proto__ value"));
                    if (!target.IsExtensible && !ReferenceEquals(target.Prototype, prototype))
                        throw new ScriptException(new ErrorValue("TypeError", "Cannot set the prototype of an object that isn't extensible"));
                    target.Prototype = prototype is NullValue ? UndefinedValue.Instance : prototype;
                }
                return Arguments.Get(args, 0);
            }),
            // Object.groupBy(items, callback): an object from each key the callback gives to a list of the items that gave it.
            Member("groupBy", args =>
            {
                ObjectValue groups = new ObjectValue(UndefinedValue.Instance);
                foreach ((IValue key, IValue item) in Group(args, "Object.groupBy"))
                {
                    IValue name = key is SymbolValue ? key : new StringValue(key.AsString());
                    if (groups[name] is not ListValue group) groups[name] = group = new ListValue(new List<IValue>());
                    group.Items.Add(item);
                }
                return groups;
            }),
        };

        /// <summary>Each item of the first argument with the key the callback (the second) gives it, for the groupBy functions.</summary>
        internal static IEnumerable<(IValue Key, IValue Item)> Group(IReadOnlyList<IValue> args, string method)
        {
            IFunction callback = Arguments.Function(args, 1, method);
            int index = 0;
            foreach (IValue item in Iteration.Values(Arguments.Get(args, 0), ValueFormatter.FormatNested(Arguments.Get(args, 0)), $"grouped by {method}").ToArray())
                yield return (callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) }), item);
        }

        /// <summary>Where a value's own properties live, for the functions that change their attributes: an object's, or a function's.</summary>
        private static ObjectValue? Store(IValue value) => value switch
        {
            ObjectValue obj => obj,
            FunctionValue function => function.OwnPropertyStore,
            _ => null,
        };

        private static bool IsObjectLike(IValue value) => PropertyAccess.IsObject(value);
    }
}

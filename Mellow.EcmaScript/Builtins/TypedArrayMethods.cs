using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>The methods of typed arrays (see <see cref="TypedArrayValue"/>), which work as the array methods of the same names do.</summary>
    internal static class TypedArrayMethods
    {
        internal static IEnumerable<string> Names => methods.Keys;

        private static readonly Dictionary<string, NativeFunction> methods = new[]
        {
            Method("at", (array, args) =>
            {
                int length = array.Length;
                double index = Integer(Arguments.Get(args, 0));
                if (index < 0) index += length;
                return index >= 0 && index < length ? array.GetElement((int)index) : UndefinedValue.Instance;
            }),
            Method("fill", (array, args) =>
            {
                int length = array.Length;
                object converted = BinaryData.Convert(array.Kind, Arguments.Get(args, 0));
                int start = Position(args, 1, length, 0);
                int end = Position(args, 2, length, length);
                if (Realm.Current.IsStandards) array.Validate();
                end = Math.Min(end, array.Length);
                for (int i = start; i < end; i++) array.SetConverted(i, converted);
                return array;
            }),
            Method("set", (array, args) =>
            {
                if (Realm.Current.IsStandards) return Set(array, args);
                IValue source = Arguments.Get(args, 0);
                int offset = BinaryData.Index(Arguments.Get(args, 1), "offset");
                // Read everything first, so copying between arrays that share a buffer works.
                List<IValue> items = source is TypedArrayValue typed ? typed.Elements() : Iteration.Values(source, ValueFormatter.FormatNested(source)).ToList();
                if ((long)offset + items.Count > array.Length) throw BinaryData.RangeError("offset is out of bounds");
                for (int i = 0; i < items.Count; i++) array.SetElement(offset + i, items[i]);
                return UndefinedValue.Instance;
            }),
            Method("subarray", (array, args) =>
            {
                int length = array.Length;
                int start = Position(args, 0, length, 0);
                int offset = array.ViewOffset + start * array.ElementSize;
                if (Realm.Current.IsStandards && array.FixedLength is null && Arguments.IsMissing(args, 1))
                    return Species(array, [array.Buffer, new IntegerValue(offset)]);
                int end = Position(args, 1, length, length);
                int count = Math.Max(0, end - start);
                return Realm.Current.IsStandards ? Species(array, [array.Buffer, new IntegerValue(offset), new IntegerValue(count)])
                    : new TypedArrayValue(array.Kind, array.Buffer, offset, count);
            }),
            Method("slice", (array, args) =>
            {
                int length = array.Length;
                int start = Position(args, 0, length, 0);
                int end = Position(args, 1, length, length);
                int count = Math.Max(0, end - start);
                if (!Realm.Current.IsStandards)
                    return BinaryData.FromItems(array.Kind, array.Elements().Skip(start).Take(count).ToList());
                TypedArrayValue result = Species(array, [new IntegerValue(count)], count);
                if (count == 0) return result;
                array.Validate();
                count = Math.Max(0, Math.Min(end, array.Length) - start);
                if (result.Kind == array.Kind) CopyBytes(array, start, result, 0, count, snapshot: false);
                else for (int index = 0; index < count; index++) result.SetElement(index, array.GetElement(start + index));
                return result;
            }),
            Method("map", (array, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "map");
                IValue thisArg = Arguments.Get(args, 1);
                int length = array.Length;
                TypedArrayValue result = Realm.Current.IsStandards ? Species(array, [new IntegerValue(length)], length)
                    : new TypedArrayValue(array.Kind, length);
                for (int index = 0; index < length; index++)
                    result.SetElement(index, Call(callback, thisArg, array.GetElement(index), index, array));
                return result;
            }),
            Method("filter", (array, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "filter");
                IValue thisArg = Arguments.Get(args, 1);
                List<IValue> kept = [];
                int length = array.Length;
                for (int index = 0; index < length; index++)
                {
                    IValue item = array.GetElement(index);
                    if (Call(callback, thisArg, item, index, array).AsBool()) kept.Add(item);
                }
                if (!Realm.Current.IsStandards) return BinaryData.FromItems(array.Kind, kept);
                TypedArrayValue result = Species(array, [new IntegerValue(kept.Count)], kept.Count);
                for (int index = 0; index < kept.Count; index++) result.SetElement(index, kept[index]);
                return result;
            }),
            Method("forEach", (array, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "forEach");
                IValue thisArg = Arguments.Get(args, 1);
                int length = array.Length;
                for (int i = 0; i < length; i++) Call(callback, thisArg, array.GetElement(i), i, array);
                return UndefinedValue.Instance;
            }),
            Method("every", (array, args) => BooleanValue.From(FindIndex(array, args, "every", forwards: true, negate: true) < 0)),
            Method("some", (array, args) => BooleanValue.From(FindIndex(array, args, "some", forwards: true) >= 0)),
            Method("find", (array, args) => Find(array, args, "find", forwards: true).Value),
            Method("findIndex", (array, args) => new IntegerValue(FindIndex(array, args, "findIndex", forwards: true))),
            Method("findLast", (array, args) => Find(array, args, "findLast", forwards: false).Value),
            Method("findLastIndex", (array, args) => new IntegerValue(FindIndex(array, args, "findLastIndex", forwards: false))),
            Method("reduce", (array, args) => Reduce(array, args, "reduce", Enumerable.Range(0, array.Length))),
            Method("reduceRight", (array, args) => Reduce(array, args, "reduceRight", Enumerable.Range(0, array.Length).Reverse())),
            Method("reverse", (array, args) =>
            {
                List<IValue> items = array.Elements();
                items.Reverse();
                for (int i = 0; i < items.Count; i++) array.SetElement(i, items[i]);
                return array;
            }),
            Method("toReversed", (array, args) =>
            {
                List<IValue> items = array.Elements();
                items.Reverse();
                return BinaryData.FromItems(array.Kind, items);
            }),
            Method("sort", (array, args) =>
            {
                List<IValue> items = Sorted(array, args);
                for (int i = 0; i < items.Count; i++) array.SetElement(i, items[i]);
                return array;
            }),
            Method("toSorted", (array, args) => BinaryData.FromItems(array.Kind, Sorted(array, args))),
            Method("with", (array, args) =>
            {
                int length = array.Length;
                double index = Integer(Arguments.Get(args, 0));
                if (index < 0) index += length;
                object replacement = BinaryData.Convert(array.Kind, Arguments.Get(args, 1));
                if (index < 0 || index >= array.Length) throw BinaryData.RangeError("Invalid typed array index");
                TypedArrayValue result = new(array.Kind, length);
                for (int current = 0; current < length; current++)
                {
                    if (current == index) result.SetConverted(current, replacement);
                    else
                    {
                        result.SetElement(current, array.GetElement(current));
                    }
                }
                return result;
            }),
            Method("copyWithin", (array, args) =>
            {
                int length = array.Length;
                int target = Position(args, 0, length, 0);
                int start = Position(args, 1, length, 0);
                int end = Position(args, 2, length, length);
                int count = Math.Min(end - start, length - target);
                if (count > 0)
                {
                    if (Realm.Current.IsStandards) array.Validate();
                    length = array.Length;
                    count = Math.Min(Math.Min(length - start, length - target), count);
                    CopyBytes(array, start, array, target, count, snapshot: true);
                }
                return array;
            }),
            Method("indexOf", (array, args) =>
            {
                IValue sought = Arguments.Get(args, 0);
                int length = array.Length;
                if (length == 0) return new IntegerValue(-1);
                for (int i = Position(args, 1, length, 0); i < Math.Min(length, array.Length); i++)
                    if (StrictlyEqual(array.GetElement(i), sought)) return new IntegerValue(i);
                return new IntegerValue(-1);
            }),
            Method("lastIndexOf", (array, args) =>
            {
                IValue sought = Arguments.Get(args, 0);
                int length = array.Length;
                if (length == 0) return new IntegerValue(-1);
                double bound = args.Count < 2 ? length - 1 : Integer(args[1]);
                int from = bound < -length ? -1 : (int)(bound < 0 ? length + bound : Math.Min(length - 1, bound));
                from = Math.Min(from, array.Length - 1);
                for (int i = from; i >= 0; i--)
                    if (StrictlyEqual(array.GetElement(i), sought)) return new IntegerValue(i);
                return new IntegerValue(-1);
            }),
            Method("includes", (array, args) =>
            {
                IValue sought = Arguments.Get(args, 0);
                int length = array.Length;
                if (length == 0) return BooleanValue.False;
                for (int i = Position(args, 1, length, 0); i < length; i++)
                    if (Operations.SameValueZero(array.GetElement(i), sought)) return BooleanValue.True;
                return BooleanValue.False;
            }),
            Method("join", (array, args) =>
            {
                int length = array.Length;
                return new StringValue(Join(array, Arguments.Text(args, 0, ","), length));
            }),
            Method("toString", (array, args) => new StringValue(Join(array, ","))),
            Method("toLocaleString", (array, args) => Realm.Current.IsStandards
                ? ArrayMethods.LocaleString(array, array.Length, args)
                : new StringValue(Join(array, ","))),
            Method("values", (array, args) => Iterator(array, ArrayMethods.ArrayIteration.Values)),
            Method("keys", (array, args) => Iterator(array, ArrayMethods.ArrayIteration.Keys)),
            Method("entries", (array, args) => Iterator(array, ArrayMethods.ArrayIteration.Entries)),
        }.ToDictionary(method => method.Name);

        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        private static NativeFunction Method(string name, Func<TypedArrayValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
            {
                TypedArrayValue array = thisValue as TypedArrayValue ??
                    throw BinaryData.TypeError($"{name} called on something that isn't a typed array");
                if (Realm.Current.IsStandards && name is not ("set" or "subarray" or "sort" or "toSorted")) array.Validate();
                return implementation(array, args);
            })
            {
                Arity = name switch
                {
                    "copyWithin" or "slice" or "subarray" or "with" => 2,
                    "entries" or "keys" or "reverse" or "toLocaleString" or "toReversed" or "toString" or "values" => 0,
                    _ => 1,
                },
            };

        private static IteratorValue Iterator(TypedArrayValue array, ArrayMethods.ArrayIteration mode)
        {
            if (Realm.Current.IsStandards) return ArrayMethods.CreateArrayIterator(array, mode);
            return new IteratorValue(mode switch
            {
                ArrayMethods.ArrayIteration.Keys => Enumerable.Range(0, array.Length).Select(index => (IValue)new IntegerValue(index)),
                ArrayMethods.ArrayIteration.Entries => array.Iterate().Select((item, index) => (IValue)new ListValue([new IntegerValue(index), item])),
                _ => array.Iterate(),
            }, IteratorKind.Array);
        }

        internal static double Integer(IValue value)
        {
            double number = Operations.ToArithmetic(value).AsDouble();
            return double.IsNaN(number) ? 0 : Math.Truncate(number);
        }

        private static int Position(IReadOnlyList<IValue> args, int index, int length, int missing)
        {
            if (Arguments.IsMissing(args, index)) return missing;
            double position = Integer(args[index]);
            if (position < 0) position += length;
            return (int)Math.Clamp(position, 0, length);
        }

        private static TypedArrayValue Species(TypedArrayValue array, IValue[] args, int minimumLength = 0)
        {
            IFunction fallback = Realm.Current.BinaryIntrinsics.TypedConstructor(array.Kind);
            IFunction constructor = CallOperations.SpeciesConstructor(array, fallback);
            if (CallOperations.Construct(constructor, args, constructor) is not TypedArrayValue result)
                throw BinaryData.TypeError("The species did not create a typed array");
            result.Validate();
            if (result.Length < minimumLength || BinaryData.IsBigInt(result.Kind) != BinaryData.IsBigInt(array.Kind))
                throw BinaryData.TypeError("The species created an incompatible typed array");
            return result;
        }

        private static IValue Set(TypedArrayValue target, IReadOnlyList<IValue> args)
        {
            double offset = Integer(Arguments.Get(args, 1));
            if (offset < 0) throw BinaryData.RangeError("Invalid typed array offset");
            target.Validate();
            int capacity = target.Length;
            if (Arguments.Get(args, 0) is TypedArrayValue source)
            {
                source.Validate();
                int length = source.Length;
                if (offset + length > capacity) throw BinaryData.RangeError("The source exceeds the target array");
                if (BinaryData.IsBigInt(target.Kind) != BinaryData.IsBigInt(source.Kind))
                    throw BinaryData.TypeError("Cannot copy between Number and BigInt typed arrays");
                int start = (int)offset;
                if (target.Kind == source.Kind) CopyBytes(source, 0, target, start, length, snapshot: true);
                else
                {
                    List<IValue> values = source.Elements();
                    for (int index = 0; index < length; index++) target.SetElement(start + index, values[index]);
                }
            }
            else
            {
                IValue sourceObject = Conversions.ToObject(Arguments.Get(args, 0));
                double length = Math.Max(0, Integer(sourceObject[new StringValue("length")]));
                if (offset + length > capacity) throw BinaryData.RangeError("The source exceeds the target array");
                for (int index = 0; index < length; index++)
                    target.SetElement((int)offset + index, BinaryData.ArrayLikeItem(sourceObject, index));
            }
            return UndefinedValue.Instance;
        }

        internal static void CopyBytes(TypedArrayValue source, int start, TypedArrayValue target, int offset, int count, bool snapshot)
        {
            if (count <= 0) return;
            int from = source.ViewOffset + start * source.ElementSize;
            int to = target.ViewOffset + offset * target.ElementSize;
            int bytes = count * source.ElementSize;
            if (ReferenceEquals(source.Buffer.Memory, target.Buffer.Memory))
            {
                lock (source.Buffer.SyncRoot)
                {
                    if (source.Buffer.SharedMemory is SharedBufferMemory shared)
                    {
                        int step = snapshot && from < to ? -1 : 1;
                        int first = step == 1 ? 0 : bytes - 1;
                        for (int index = first; index >= 0 && index < bytes; index += step)
                        {
                            ulong value = shared.ReadBits(from + index, 1);
                            shared.UpdateBits(to + index, 1, _ => value);
                        }
                    }
                    else
                    {
                        byte[] data = source.Buffer.Data;
                        if (snapshot) Array.Copy(data, from, data, to, bytes);
                        else for (int index = 0; index < bytes; index++) data[to + index] = data[from + index];
                    }
                }
                return;
            }
            byte[] copy;
            lock (source.Buffer.SyncRoot) copy = source.Buffer.ReadBytes(from, bytes);
            lock (target.Buffer.SyncRoot) target.Buffer.WriteBytes(to, copy);
        }

        private static IValue Call(IFunction callback, IValue thisArg, IValue item, int index, TypedArrayValue array) =>
            callback.Call(thisArg, new[] { item, new IntegerValue(index), array });

        /// <summary>The first (or last) index where the callback's result is truthy (or, with <paramref name="negate"/>, falsy), or -1.</summary>
        private static int FindIndex(TypedArrayValue array, IReadOnlyList<IValue> args, string name, bool forwards, bool negate = false) =>
            Find(array, args, name, forwards, negate).Index;

        private static (int Index, IValue Value) Find(TypedArrayValue array, IReadOnlyList<IValue> args, string name, bool forwards, bool negate = false)
        {
            IFunction callback = Arguments.Function(args, 0, name);
            IValue thisArg = Arguments.Get(args, 1);
            int length = array.Length;
            for (int n = 0; n < length; n++)
            {
                int i = forwards ? n : length - 1 - n;
                IValue value = array.GetElement(i);
                if (Call(callback, thisArg, value, i, array).AsBool() != negate) return (i, value);
            }
            return (-1, UndefinedValue.Instance);
        }

        private static IValue Reduce(TypedArrayValue array, IReadOnlyList<IValue> args, string name, IEnumerable<int> order)
        {
            IFunction callback = Arguments.Function(args, 0, name);
            using IEnumerator<int> each = order.GetEnumerator();
            IValue accumulator;
            if (args.Count > 1) accumulator = args[1];
            else if (each.MoveNext()) accumulator = array.GetElement(each.Current);
            else throw BinaryData.TypeError("Reduce of empty array with no initial value");
            while (each.MoveNext())
                accumulator = callback.Call(UndefinedValue.Instance, new[] { accumulator, array.GetElement(each.Current), new IntegerValue(each.Current), array });
            return accumulator;
        }

        /// <summary>The elements in order: by number (not as text, unlike arrays), with NaN last, or by the comparer given.</summary>
        private static List<IValue> Sorted(TypedArrayValue array, IReadOnlyList<IValue> args)
        {
            IFunction? comparer = Arguments.IsMissing(args, 0) ? null : Arguments.Function(args, 0, "sort");
            if (Realm.Current.IsStandards) array.Validate();
            Comparison<IValue> compare = comparer is null
                ? (a, b) => a is BigIntValue x && b is BigIntValue y ? x.Value.CompareTo(y.Value) : CompareNumbers(a.AsDouble(), b.AsDouble())
                : (a, b) =>
                {
                    double result = comparer.Call(UndefinedValue.Instance, new[] { a, b }).AsDouble();
                    return double.IsNaN(result) ? 0 : Math.Sign(result);
                };
            // A stable sort, as JavaScript's is.
            try { return array.Elements().OrderBy(item => item, Comparer<IValue>.Create(compare)).ToList(); }
            catch (InvalidOperationException exception) when (exception.InnerException is ScriptException abrupt)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(abrupt);
                throw;
            }
        }

        private static int CompareNumbers(double a, double b)
        {
            if (double.IsNaN(a)) return double.IsNaN(b) ? 0 : 1;
            if (double.IsNaN(b)) return -1;
            if (a == 0 && b == 0) return double.IsNegative(a) == double.IsNegative(b) ? 0 : double.IsNegative(a) ? -1 : 1;
            return a.CompareTo(b);
        }

        private static bool StrictlyEqual(IValue a, IValue b) =>
            Operations.SameValueZero(a, b) && !(a is NumberValue { Value: double.NaN });

        private static string Join(TypedArrayValue array, string separator, int? length = null) =>
            string.Join(separator, Enumerable.Range(0, length ?? array.Length).Select(index =>
                array.GetElement(index) is IValue value && value is not UndefinedValue ? value.AsString() : ""));
    }
}

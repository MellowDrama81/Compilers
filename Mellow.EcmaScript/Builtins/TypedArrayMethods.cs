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
                long index = Operations.ToInteger(Arguments.Get(args, 0));
                if (index < 0) index += array.Length;
                return index >= 0 && index < array.Length ? array.GetElement((int)index) : UndefinedValue.Instance;
            }),
            Method("fill", (array, args) =>
            {
                int start = Arguments.Position(args, 1, array.Length, 0);
                int end = Arguments.Position(args, 2, array.Length, array.Length);
                IValue value = Arguments.Get(args, 0);
                BinaryData.Convert(array.Kind, value);
                for (int i = start; i < end; i++) array.SetElement(i, value);
                return array;
            }),
            Method("set", (array, args) =>
            {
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
                int start = Arguments.Position(args, 0, array.Length, 0);
                int end = Arguments.Position(args, 1, array.Length, array.Length);
                return new TypedArrayValue(array.Kind, array.Buffer, array.ByteOffset + start * array.ElementSize, Math.Max(0, end - start));
            }),
            Method("slice", (array, args) =>
            {
                int start = Arguments.Position(args, 0, array.Length, 0);
                int end = Arguments.Position(args, 1, array.Length, array.Length);
                return BinaryData.FromItems(array.Kind, array.Elements().Skip(start).Take(Math.Max(0, end - start)).ToList());
            }),
            Method("map", (array, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "map");
                IValue thisArg = Arguments.Get(args, 1);
                return BinaryData.FromItems(array.Kind, array.Elements().Select((item, index) => Call(callback, thisArg, item, index, array)).ToList());
            }),
            Method("filter", (array, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "filter");
                IValue thisArg = Arguments.Get(args, 1);
                return BinaryData.FromItems(array.Kind, array.Elements().Where((item, index) => Call(callback, thisArg, item, index, array).AsBool()).ToList());
            }),
            Method("forEach", (array, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "forEach");
                IValue thisArg = Arguments.Get(args, 1);
                for (int i = 0; i < array.Length; i++) Call(callback, thisArg, array.GetElement(i), i, array);
                return UndefinedValue.Instance;
            }),
            Method("every", (array, args) => BooleanValue.From(FindIndex(array, args, "every", forwards: true, negate: true) < 0)),
            Method("some", (array, args) => BooleanValue.From(FindIndex(array, args, "some", forwards: true) >= 0)),
            Method("find", (array, args) => ElementAt(array, FindIndex(array, args, "find", forwards: true))),
            Method("findIndex", (array, args) => new IntegerValue(FindIndex(array, args, "findIndex", forwards: true))),
            Method("findLast", (array, args) => ElementAt(array, FindIndex(array, args, "findLast", forwards: false))),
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
                long index = Operations.ToInteger(Arguments.Get(args, 0));
                if (index < 0) index += array.Length;
                if (index < 0 || index >= array.Length) throw BinaryData.RangeError("Invalid typed array index");
                List<IValue> items = array.Elements();
                items[(int)index] = Arguments.Get(args, 1);
                return BinaryData.FromItems(array.Kind, items);
            }),
            Method("copyWithin", (array, args) =>
            {
                int target = Arguments.Position(args, 0, array.Length, 0);
                int start = Arguments.Position(args, 1, array.Length, 0);
                int end = Arguments.Position(args, 2, array.Length, array.Length);
                int count = Math.Min(end - start, array.Length - target);
                if (count > 0)
                    Array.Copy(array.Buffer.Data, array.ByteOffset + start * array.ElementSize,
                        array.Buffer.Data, array.ByteOffset + target * array.ElementSize, count * array.ElementSize);
                return array;
            }),
            Method("indexOf", (array, args) =>
            {
                IValue sought = Arguments.Get(args, 0);
                for (int i = Arguments.Position(args, 1, array.Length, 0); i < array.Length; i++)
                    if (StrictlyEqual(array.GetElement(i), sought)) return new IntegerValue(i);
                return new IntegerValue(-1);
            }),
            Method("lastIndexOf", (array, args) =>
            {
                IValue sought = Arguments.Get(args, 0);
                int from = Arguments.IsMissing(args, 1) ? array.Length - 1 : Math.Min(array.Length - 1, Arguments.Position(args, 1, array.Length, array.Length - 1));
                for (int i = from; i >= 0; i--)
                    if (StrictlyEqual(array.GetElement(i), sought)) return new IntegerValue(i);
                return new IntegerValue(-1);
            }),
            Method("includes", (array, args) =>
            {
                IValue sought = Arguments.Get(args, 0);
                for (int i = Arguments.Position(args, 1, array.Length, 0); i < array.Length; i++)
                    if (Operations.SameValueZero(array.GetElement(i), sought)) return BooleanValue.True;
                return BooleanValue.False;
            }),
            Method("join", (array, args) => new StringValue(Join(array, Arguments.Text(args, 0, ",")))),
            Method("toString", (array, args) => new StringValue(Join(array, ","))),
            Method("toLocaleString", (array, args) => new StringValue(Join(array, ","))),
            Method("values", (array, args) => new IteratorValue(array.Iterate(), IteratorKind.Array)),
            Method("keys", (array, args) => new IteratorValue(Enumerable.Range(0, array.Length).Select(index => (IValue)new IntegerValue(index)), IteratorKind.Array)),
            Method("entries", (array, args) => new IteratorValue(array.Iterate().Select((item, index) => (IValue)new ListValue(new[] { new IntegerValue(index), item })), IteratorKind.Array)),
        }.ToDictionary(method => method.Name);

        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        private static NativeFunction Method(string name, Func<TypedArrayValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(
                thisValue as TypedArrayValue ?? throw BinaryData.TypeError($"{name} called on something that isn't a typed array"), args));

        private static IValue Call(IFunction callback, IValue thisArg, IValue item, int index, TypedArrayValue array) =>
            callback.Call(thisArg, new[] { item, new IntegerValue(index), array });

        private static IValue ElementAt(TypedArrayValue array, int index) => index < 0 ? UndefinedValue.Instance : array.GetElement(index);

        /// <summary>The first (or last) index where the callback's result is truthy (or, with <paramref name="negate"/>, falsy), or -1.</summary>
        private static int FindIndex(TypedArrayValue array, IReadOnlyList<IValue> args, string name, bool forwards, bool negate = false)
        {
            IFunction callback = Arguments.Function(args, 0, name);
            IValue thisArg = Arguments.Get(args, 1);
            for (int n = 0; n < array.Length; n++)
            {
                int i = forwards ? n : array.Length - 1 - n;
                if (Call(callback, thisArg, array.GetElement(i), i, array).AsBool() != negate) return i;
            }
            return -1;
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
            Comparison<IValue> compare = comparer is null
                ? (a, b) => a is BigIntValue x && b is BigIntValue y ? x.Value.CompareTo(y.Value) : CompareNumbers(a.AsDouble(), b.AsDouble())
                : (a, b) =>
                {
                    double result = comparer.Call(UndefinedValue.Instance, new[] { a, b }).AsDouble();
                    return double.IsNaN(result) ? 0 : Math.Sign(result);
                };
            // A stable sort, as JavaScript's is.
            return array.Elements().Select((item, index) => (item, index))
                .OrderBy(pair => pair.item, Comparer<IValue>.Create(compare)).ThenBy(pair => pair.index)
                .Select(pair => pair.item).ToList();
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

        private static string Join(TypedArrayValue array, string separator) =>
            string.Join(separator, array.Iterate().Select(item => item.AsString()));
    }
}

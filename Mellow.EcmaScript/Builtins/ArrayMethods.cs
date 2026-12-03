using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// Built-in methods available on every list: <c>[1, 2].map(function(x) { return x * 2; })</c>.
    /// They follow JavaScript's semantics unless noted.
    /// </summary>
    public static partial class ArrayMethods
    {
        private static readonly Dictionary<string, NativeFunction> methods = new[]
        {
            // Mutators
            Method("push", (list, args) =>
            {
                list.CheckChange(adds: args.Count > 0, removes: false, writes: false);
                list.Items.AddRange(args);
                return new IntegerValue(list.Items.Count);
            }),
            Method("pop", (list, args) =>
            {
                if (list.Items.Count == 0) return UndefinedValue.Instance;
                list.CheckChange(adds: false, removes: true, writes: false);
                IValue last = list.Items[^1];
                list.Items.RemoveAt(list.Items.Count - 1);
                return last;
            }),
            Method("shift", (list, args) =>
            {
                if (list.Items.Count == 0) return UndefinedValue.Instance;
                list.CheckChange(adds: false, removes: true, writes: true);
                IValue first = list.Items[0];
                list.Items.RemoveAt(0);
                return first;
            }),
            Method("unshift", (list, args) =>
            {
                list.CheckChange(adds: args.Count > 0, removes: false, writes: args.Count > 0);
                list.Items.InsertRange(0, args);
                return new IntegerValue(list.Items.Count);
            }),
            Method("splice", (list, args) =>
            {
                int start = Arguments.Position(args, 0, list.Items.Count, 0);
                int deleteCount = Arguments.IsMissing(args, 1)
                    ? list.Items.Count - start
                    : Math.Clamp(Arguments.Integer(args, 1, 0), 0, list.Items.Count - start);
                int inserted = Math.Max(0, args.Count - 2);
                list.CheckChange(adds: inserted > deleteCount, removes: deleteCount > inserted, writes: inserted + deleteCount > 0);
                List<IValue> removed = list.Items.GetRange(start, deleteCount);
                list.Items.RemoveRange(start, deleteCount);
                list.Items.InsertRange(start, args.Skip(2));
                return new ListValue(removed);
            }),
            Method("reverse", (list, args) =>
            {
                list.CheckChange(adds: false, removes: false, writes: list.Items.Count > 1);
                list.Items.Reverse();
                return list;
            }),
            Method("sort", (list, args) =>
            {
                list.CheckChange(adds: false, removes: false, writes: list.Items.Count > 1);
                // As in JavaScript, with no comparer items are compared as text (so [10, 9, 1] sorts to [1, 10, 9]), and
                // undefined items go last without being compared.
                Comparison<IValue> compare = Arguments.IsMissing(args, 0)
                    ? (left, right) => string.CompareOrdinal(left.AsString(), right.AsString())
                    : CompareWith(Arguments.Function(args, 0, "sort"));
                // OrderBy is stable, like JavaScript's sort.
                IValue[] sorted = list.Items.Where(item => item is not UndefinedValue)
                    .OrderBy(item => item, Comparer<IValue>.Create(compare))
                    .Concat(list.Items.Where(item => item is UndefinedValue)).ToArray();
                list.Items.Clear();
                list.Items.AddRange(sorted);
                return list;
            }),

            // Accessors
            Method("slice", (list, args) =>
            {
                int start = Arguments.Position(args, 0, list.Items.Count, 0);
                int end = Arguments.Position(args, 1, list.Items.Count, list.Items.Count);
                return new ListValue(end > start ? list.Items.GetRange(start, end - start) : Enumerable.Empty<IValue>());
            }),
            Method("concat", (list, args) =>
            {
                List<IValue> result = new List<IValue>(list.Items);
                foreach (IValue argument in args)
                {
                    if (argument is ListValue other) result.AddRange(other.Items);
                    else result.Add(argument);
                }
                return new ListValue(result);
            }),
            // indexOf and lastIndexOf compare strictly (===), and includes treats NaN as equal to itself, as in JavaScript.
            Method("indexOf", (list, args) => new IntegerValue(list.Items.FindIndex(item => Operations.StrictlyEquals(item, Arguments.Get(args, 0))))),
            Method("lastIndexOf", (list, args) => new IntegerValue(list.Items.FindLastIndex(item => Operations.StrictlyEquals(item, Arguments.Get(args, 0))))),
            Method("includes", (list, args) => BooleanValue.From(list.Items.Any(item => Operations.SameValueZero(item, Arguments.Get(args, 0))))),
            Method("join", (list, args) =>
            {
                string separator = Arguments.Text(args, 0, ",");
                // A list being joined joins as nothing where it contains itself, as in JavaScript.
                joining ??= new HashSet<IValue>(ReferenceEqualityComparer.Instance);
                if (!joining.Add(list)) return new StringValue("");
                try
                {
                    return new StringValue(string.Join(separator, list.Items.ToArray().Select(JoinText)));
                }
                finally
                {
                    joining.Remove(list);
                }
            }),

            // Iteration. Callbacks receive (element, index, list), with the optional second argument as this.
            Method("forEach", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "forEach");
                ForEach(list, callback, Arguments.Get(args, 1), (item, result) => true);
                return UndefinedValue.Instance;
            }),
            Method("map", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "map");
                List<IValue> result = new List<IValue>();
                ForEach(list, callback, Arguments.Get(args, 1), (item, mapped) => { result.Add(mapped); return true; });
                return new ListValue(result);
            }),
            Method("filter", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "filter");
                List<IValue> result = new List<IValue>();
                ForEach(list, callback, Arguments.Get(args, 1), (item, keep) => { if (keep.AsBool()) result.Add(item); return true; });
                return new ListValue(result);
            }),
            Method("find", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "find");
                IValue found = UndefinedValue.Instance;
                ForEach(list, callback, Arguments.Get(args, 1), (item, match) => { if (match.AsBool()) { found = item; return false; } return true; });
                return found;
            }),
            Method("findIndex", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "findIndex");
                int index = 0, found = -1;
                ForEach(list, callback, Arguments.Get(args, 1), (item, match) => { if (match.AsBool()) { found = index; return false; } index++; return true; });
                return new IntegerValue(found);
            }),
            Method("some", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "some");
                bool any = false;
                ForEach(list, callback, Arguments.Get(args, 1), (item, match) => { any = match.AsBool(); return !any; });
                return BooleanValue.From(any);
            }),
            Method("every", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "every");
                bool all = true;
                ForEach(list, callback, Arguments.Get(args, 1), (item, match) => { all = match.AsBool(); return all; });
                return BooleanValue.From(all);
            }),
            Method("reduce", (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "reduce");
                int start = 0;
                IValue accumulator;
                if (args.Count > 1)
                {
                    accumulator = args[1];
                }
                else
                {
                    if (list.Items.Count == 0) throw new Exception("reduce of an empty list with no initial value");
                    accumulator = list.Items[0];
                    start = 1;
                }
                for (int i = start; i < list.Items.Count; i++)
                    accumulator = callback.Call(UndefinedValue.Instance, new[] { accumulator, list.Items[i], new IntegerValue(i), list });
                return accumulator;
            }),
        }.Concat(AddedMethods()).ToDictionary(method => method.Name);

        /// <summary>The built-in method called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Get(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        public static IEnumerable<string> Names => methods.Keys;

        private static NativeFunction Method(string name, Func<ListValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) =>
                implementation(thisValue as ListValue ?? throw new Exception($"{name} called on something that isn't a list"), args));

        /// <summary>
        /// Calls <paramref name="callback"/> with (element, index, list), and <paramref name="thisArg"/> as <c>this</c>, for each element, over a snapshot of the
        /// list, passing each result to <paramref name="handle"/>. Stops when <paramref name="handle"/> returns false.
        /// </summary>
        private static void ForEach(ListValue list, IFunction callback, IValue thisArg, Func<IValue, IValue, bool> handle)
        {
            IValue[] items = list.Items.ToArray();
            for (int i = 0; i < items.Length; i++)
            {
                IValue result = callback.Call(thisArg, new[] { items[i], new IntegerValue(i), list });
                if (!handle(items[i], result)) return;
            }
        }

        private static Comparison<IValue> CompareWith(IFunction comparer) => (left, right) =>
        {
            double result = comparer.Call(UndefinedValue.Instance, new[] { left, right }).AsDouble();
            return result < 0 ? -1 : result > 0 ? 1 : 0;
        };

        /// <summary>The lists being joined on this thread, so a list that contains itself joins as empty there, as in JavaScript.</summary>
        [ThreadStatic]
        private static HashSet<IValue>? joining;

        /// <summary>An item as <c>join</c> writes it: <c>null</c> and <c>undefined</c> as nothing, anything else as text, so a nested list's items are joined too.</summary>
        private static string JoinText(IValue value) => value is NullValue or UndefinedValue ? "" : value.AsString();
    }
}

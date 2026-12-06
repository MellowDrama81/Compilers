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
            ArrayMethod("push", 1, (list, args) =>
            {
                list.CheckChange(adds: args.Count > 0, removes: false, writes: false);
                list.Items.AddRange(args);
                return new IntegerValue(list.Items.Count);
            }, Push),
            ArrayMethod("pop", 0, (list, args) =>
            {
                if (list.Items.Count == 0) return UndefinedValue.Instance;
                list.CheckChange(adds: false, removes: true, writes: false);
                IValue last = list[list.Items.Count - 1];
                list.Items.RemoveAt(list.Items.Count - 1);
                return last;
            }, (array, _) => Pop(array)),
            ArrayMethod("shift", 0, (list, args) =>
            {
                if (list.Items.Count == 0) return UndefinedValue.Instance;
                list.CheckChange(adds: false, removes: true, writes: true);
                IValue first = list[0];
                list.Items.RemoveAt(0);
                return first;
            }, (array, _) => Shift(array)),
            ArrayMethod("unshift", 1, (list, args) =>
            {
                list.CheckChange(adds: args.Count > 0, removes: false, writes: args.Count > 0);
                list.Items.InsertRange(0, args);
                return new IntegerValue(list.Items.Count);
            }, Unshift),
            ArrayMethod("splice", 2, (list, args) =>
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
            }, Splice),
            ArrayMethod("reverse", 0, (list, args) =>
            {
                list.CheckChange(adds: false, removes: false, writes: list.Items.Count > 1);
                list.Items.Reverse();
                return list;
            }, (array, _) => Reverse(array)),
            ArrayMethod("sort", 1, (list, args) =>
            {
                // As in JavaScript, with no comparer items are compared as text (so [10, 9, 1] sorts to [1, 10, 9]), and
                // undefined items go last without being compared.
                Comparison<IValue> compare = Arguments.IsMissing(args, 0)
                    ? (left, right) => string.CompareOrdinal(left.AsString(), right.AsString())
                    : CompareWith(Arguments.Function(args, 0, "sort"));
                list.CheckChange(adds: false, removes: false, writes: list.Items.Count > 1);
                // OrderBy is stable, like JavaScript's sort.
                IValue[] sorted = list.Items.Where(item => item is not UndefinedValue)
                    .OrderBy(item => item, Comparer<IValue>.Create(compare))
                    .Concat(list.Items.Where(item => item is UndefinedValue)).ToArray();
                list.Items.Clear();
                list.Items.AddRange(sorted);
                return list;
            }, (array, args) => Sort(array, Arguments.Get(args, 0))),

            // Accessors
            ArrayMethod("slice", 2, (list, args) =>
            {
                int start = Arguments.Position(args, 0, list.Items.Count, 0);
                int end = Arguments.Position(args, 1, list.Items.Count, list.Items.Count);
                return new ListValue(end > start ? list.Items.GetRange(start, end - start) : Enumerable.Empty<IValue>());
            }, Slice),
            ArrayMethod("concat", 1, (list, args) =>
            {
                List<IValue> result = new List<IValue>(list.Items);
                foreach (IValue argument in args)
                {
                    if (argument is ListValue other) result.AddRange(other.Items);
                    else result.Add(argument);
                }
                return new ListValue(result);
            }, Concat),
            // indexOf and lastIndexOf compare strictly (===), and includes treats NaN as equal to itself, as in JavaScript.
            ArrayMethod("indexOf", 1, (list, args) => new IntegerValue(list.Items.FindIndex(item => Operations.StrictlyEquals(item, Arguments.Get(args, 0)))),
                (array, args) => new IntegerValue(Search(array, args, backwards: false, includes: false))),
            ArrayMethod("lastIndexOf", 1, (list, args) => new IntegerValue(list.Items.FindLastIndex(item => Operations.StrictlyEquals(item, Arguments.Get(args, 0)))),
                (array, args) => new IntegerValue(Search(array, args, backwards: true, includes: false))),
            ArrayMethod("includes", 1, (list, args) => BooleanValue.From(list.Iterate().Any(item => Operations.SameValueZero(item, Arguments.Get(args, 0)))),
                (array, args) => BooleanValue.From(Search(array, args, backwards: false, includes: true) >= 0)),
            ArrayMethod("join", 1, (list, args) =>
            {
                string separator = Arguments.Text(args, 0, ",");
                // A list being joined joins as nothing where it contains itself, as in JavaScript.
                joining ??= new HashSet<IValue>(ReferenceEqualityComparer.Instance);
                if (!joining.Add(list)) return new StringValue("");
                try
                {
                    return new StringValue(Operations.Join(separator, list.Iterate().ToArray().Select(JoinText)));
                }
                finally
                {
                    joining.Remove(list);
                }
            }, Join),

            // Iteration. Callbacks receive (element, index, list), with the optional second argument as this.
            ArrayMethod("forEach", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "forEach");
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, result) => true);
                return UndefinedValue.Instance;
            }, (array, args) => VisitArray(array, args, "forEach")),
            ArrayMethod("map", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "map");
                List<IValue> result = Enumerable.Repeat(ListValue.Hole, list.Length).ToList();
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, mapped) => { result[index] = mapped; return true; });
                return new ListValue(result);
            }, (array, args) => Transform(array, args, filter: false)),
            ArrayMethod("filter", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "filter");
                List<IValue> result = new List<IValue>();
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, keep) => { if (keep.AsBool()) result.Add(item); return true; });
                return new ListValue(result);
            }, (array, args) => Transform(array, args, filter: true)),
            ArrayMethod("find", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "find");
                IValue found = UndefinedValue.Instance;
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, match) =>
                {
                    if (!match.AsBool()) return true;
                    found = item;
                    return false;
                }, visitHoles: true);
                return found;
            }, (array, args) => VisitArray(array, args, "find")),
            ArrayMethod("findIndex", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "findIndex");
                int found = -1;
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, match) =>
                {
                    if (!match.AsBool()) return true;
                    found = index;
                    return false;
                }, visitHoles: true);
                return new IntegerValue(found);
            }, (array, args) => VisitArray(array, args, "findIndex")),
            ArrayMethod("some", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "some");
                bool any = false;
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, match) => { any = match.AsBool(); return !any; });
                return BooleanValue.From(any);
            }, (array, args) => VisitArray(array, args, "some")),
            ArrayMethod("every", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "every");
                bool all = true;
                ForEach(list, callback, Arguments.Get(args, 1), (index, item, match) => { all = match.AsBool(); return all; });
                return BooleanValue.From(all);
            }, (array, args) => VisitArray(array, args, "every")),
            ArrayMethod("reduce", 1, (list, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "reduce");
                int length = list.Length;
                int start = 0;
                IValue accumulator;
                if (args.Count > 1)
                {
                    accumulator = args[1];
                }
                else
                {
                    while (start < length && !list.HasProperty(start)) start++;
                    if (start == length) throw new ScriptException(new ErrorValue("TypeError", "reduce of an empty list with no initial value"));
                    accumulator = list[start++];
                }
                for (int i = start; i < length; i++)
                    if (list.HasProperty(i))
                        accumulator = callback.Call(UndefinedValue.Instance, new[] { accumulator, list[i], new IntegerValue(i), list });
                return accumulator;
            }, (array, args) => Reduce(array, args, backwards: false)),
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
        private static void ForEach(ListValue list, IFunction callback, IValue thisArg,
            Func<int, IValue, IValue, bool> handle, bool visitHoles = false)
        {
            IValue[]? snapshot = Realm.Current.IsStandards ? null : list.Items.ToArray();
            int length = list.Length;
            for (int i = 0; i < length; i++)
            {
                if (snapshot is null && !visitHoles && !list.HasProperty(i)) continue;
                IValue item = snapshot is null ? list[i] : snapshot[i];
                IValue result = callback.Call(thisArg, new[] { item, new IntegerValue(i), list });
                if (!handle(i, item, result)) return;
            }
        }

        internal static Comparison<IValue> CompareWith(IFunction comparer) => (left, right) =>
        {
            IValue value = comparer.Call(UndefinedValue.Instance, new[] { left, right });
            double result = Operations.ToArithmetic(value).AsDouble();
            return result < 0 ? -1 : result > 0 ? 1 : 0;
        };

        /// <summary>The lists being joined on this thread, so a list that contains itself joins as empty there, as in JavaScript.</summary>
        [ThreadStatic]
        private static HashSet<IValue>? joining;

        /// <summary>An item as <c>join</c> writes it: <c>null</c> and <c>undefined</c> as nothing, anything else as text, so a nested list's items are joined too.</summary>
        private static string JoinText(IValue value) => value is NullValue or UndefinedValue ? "" : value.AsString();
    }
}

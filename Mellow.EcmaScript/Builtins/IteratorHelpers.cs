using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// The iterator helpers every built-in iterator has (those of lists, strings, Maps and Sets, generators, and those
    /// <c>Iterator.from</c> gives): <c>map</c>, <c>filter</c>, <c>take</c>, <c>drop</c> and <c>flatMap</c>, which give
    /// new iterators that work lazily, one item at a time; and <c>reduce</c>, <c>toArray</c>, <c>forEach</c>,
    /// <c>some</c>, <c>every</c> and <c>find</c>, which consume the iterator. Also the <c>Iterator</c> global.
    /// </summary>
    internal static class IteratorHelpers
    {
        private static readonly Dictionary<string, NativeFunction> methods = new[]
        {
            Lazy("map", (items, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "map");
                return Map(items, callback);
            }),
            Lazy("filter", (items, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "filter");
                return Filter(items, callback);
            }),
            Lazy("take", (items, args) => Take(items, Limit(args, "take"))),
            Lazy("drop", (items, args) => Drop(items, Limit(args, "drop"))),
            Lazy("flatMap", (items, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "flatMap");
                return FlatMap(items, callback);
            }),
            Eager("reduce", (items, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "reduce");
                using IEnumerator<IValue> each = items.GetEnumerator();
                long index = 0;
                IValue accumulator;
                if (args.Count > 1) accumulator = args[1];
                else if (each.MoveNext()) { accumulator = each.Current; index = 1; }
                else throw new ScriptException(new ErrorValue("TypeError", "Reduce of empty iterator with no initial value"));
                while (each.MoveNext())
                    accumulator = callback.Call(UndefinedValue.Instance, new[] { accumulator, each.Current, new IntegerValue(index++) });
                return accumulator;
            }),
            Eager("toArray", (items, args) => new ListValue(items.ToList())),
            Eager("forEach", (items, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "forEach");
                long index = 0;
                foreach (IValue item in items) callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) });
                return UndefinedValue.Instance;
            }),
            Eager("some", (items, args) => BooleanValue.From(First(items, Arguments.Function(args, 0, "some")) is not null)),
            Eager("every", (items, args) =>
            {
                IFunction callback = Arguments.Function(args, 0, "every");
                long index = 0;
                foreach (IValue item in items)
                    if (!callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) }).AsBool()) return BooleanValue.False;
                return BooleanValue.True;
            }),
            Eager("find", (items, args) => First(items, Arguments.Function(args, 0, "find"))?.Item ?? UndefinedValue.Instance),
        }.ToDictionary(method => method.Name);

        /// <summary>The helper called <paramref name="name"/>, or <c>undefined</c>.</summary>
        public static IValue Method(string name) => methods.TryGetValue(name, out NativeFunction? method) ? method : UndefinedValue.Instance;

        /// <summary>
        /// <c>Iterator</c>: not a constructor scripts can call, but <c>Iterator.from(value)</c> gives an iterator with the
        /// helpers, from anything iterable or anything with a <c>next()</c> method, and <c>instanceof Iterator</c> is true
        /// of built-in iterators.
        /// </summary>
        public static NativeFunction Constructor { get; } = new NativeFunction("Iterator", (thisValue, args) =>
            throw new ScriptException(new ErrorValue("TypeError", "Abstract class Iterator not directly constructable")), new[]
        {
            new KeyValuePair<string, IValue>("from", new NativeFunction("from", (thisValue, args) => From(Arguments.Get(args, 0)))),
        }) { InstanceTest = value => value is IteratorValue or GeneratorValue };

        private static IValue From(IValue source)
        {
            if (source is IteratorValue or GeneratorValue) return source;
            if (source is StringValue || Iteration.IsIterable(source))
            {
                IValue iterator = Iteration.IteratorMethod.Call(source, Array.Empty<IValue>());
                if (source is not IIterable && source[SymbolValue.Iterator] is IFunction method) iterator = method.Call(source, Array.Empty<IValue>());
                return iterator is IteratorValue or GeneratorValue ? iterator : new IteratorValue(Steps(iterator));
            }
            if (PropertyAccess.IsObject(source) && source[new StringValue("next")] is IFunction)
                return new IteratorValue(Steps(source));
            throw new ScriptException(new ErrorValue("TypeError", $"{ValueFormatter.FormatNested(source)} is not an iterator or iterable"));
        }

        /// <summary>
        /// The items an iterator gives, by calling its <c>next()</c>; a built-in one is stepped directly. Stopping early
        /// calls its <c>return()</c>, as JavaScript's helpers do.
        /// </summary>
        public static IEnumerable<IValue> Steps(IValue iterator)
        {
            if (iterator is IIterable iterable)
            {
                foreach (IValue item in iterable.Iterate()) yield return item;
                yield break;
            }

            if (iterator[new StringValue("next")] is not IFunction next)
                throw new ScriptException(new ErrorValue("TypeError", "The iterator has no next method"));
            bool finished = false;
            try
            {
                while (true)
                {
                    finished = true;
                    IValue result = next.Call(iterator, Array.Empty<IValue>());
                    if (!PropertyAccess.IsObject(result))
                        throw new ScriptException(new ErrorValue("TypeError", $"Iterator result {ValueFormatter.FormatNested(result)} is not an object"));
                    if (result[new StringValue("done")].AsBool()) yield break;
                    IValue item = result[new StringValue("value")];
                    finished = false;
                    yield return item;
                }
            }
            finally
            {
                if (!finished && iterator[new StringValue("return")] is IFunction close) close.Call(iterator, Array.Empty<IValue>());
            }
        }

        private static IEnumerable<IValue> Map(IEnumerable<IValue> items, IFunction callback)
        {
            long index = 0;
            foreach (IValue item in items) yield return callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) });
        }

        private static IEnumerable<IValue> Filter(IEnumerable<IValue> items, IFunction callback)
        {
            long index = 0;
            foreach (IValue item in items)
                if (callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) }).AsBool()) yield return item;
        }

        private static IEnumerable<IValue> Take(IEnumerable<IValue> items, double limit)
        {
            if (limit <= 0) yield break;
            double taken = 0;
            foreach (IValue item in items)
            {
                yield return item;
                if (++taken >= limit) yield break;
            }
        }

        private static IEnumerable<IValue> Drop(IEnumerable<IValue> items, double limit)
        {
            double skipped = 0;
            foreach (IValue item in items)
            {
                if (skipped < limit) { skipped++; continue; }
                yield return item;
            }
        }

        private static IEnumerable<IValue> FlatMap(IEnumerable<IValue> items, IFunction callback)
        {
            long index = 0;
            foreach (IValue item in items)
            {
                IValue inner = callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) });
                // As in JavaScript, a string isn't flattened into its characters: only iterators and iterable objects are.
                if (inner is StringValue || !(Iteration.IsIterable(inner) || PropertyAccess.IsObject(inner) && inner[new StringValue("next")] is IFunction))
                    throw new ScriptException(new ErrorValue("TypeError", $"flatMap callback result {ValueFormatter.FormatNested(inner)} is not an iterator or iterable"));
                IEnumerable<IValue> innerItems = Iteration.IsIterable(inner) ? Iteration.Values(inner, "flatMap result") : Steps(inner);
                foreach (IValue innerItem in innerItems) yield return innerItem;
            }
        }

        private static (IValue Item, bool Found)? First(IEnumerable<IValue> items, IFunction callback)
        {
            long index = 0;
            foreach (IValue item in items)
                if (callback.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(index++) }).AsBool()) return (item, true);
            return null;
        }

        /// <summary>The count for <c>take</c> or <c>drop</c>: a number that isn't negative (Infinity is allowed).</summary>
        private static double Limit(IReadOnlyList<IValue> args, string name)
        {
            double limit = Operations.ToArithmetic(Arguments.Get(args, 0)).AsDouble();
            if (double.IsNaN(limit)) throw new ScriptException(new ErrorValue("RangeError", $"{name} must be given a number"));
            limit = Math.Truncate(limit);
            if (limit < 0) throw new ScriptException(new ErrorValue("RangeError", $"{name} must be given a number that isn't negative"));
            return limit;
        }

        private static NativeFunction Lazy(string name, Func<IEnumerable<IValue>, IReadOnlyList<IValue>, IEnumerable<IValue>> implementation) =>
            new NativeFunction(name, (thisValue, args) => new IteratorValue(implementation(Steps(Check(thisValue, name)), args)));

        private static NativeFunction Eager(string name, Func<IEnumerable<IValue>, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(Steps(Check(thisValue, name)), args));

        private static IValue Check(IValue thisValue, string name) => PropertyAccess.IsObject(thisValue)
            ? thisValue
            : throw new ScriptException(new ErrorValue("TypeError", $"Iterator.prototype.{name} called on something that isn't an iterator"));

        #region Array.fromAsync and Promise.withResolvers

        /// <summary>
        /// <c>Array.fromAsync(items, mapFn?)</c>: a promise for a list of what an async iterable gives (or an iterable's
        /// items, each awaited), mapped by <c>mapFn</c> if given, whose results are awaited too.
        /// </summary>
        public static IValue FromAsync(IReadOnlyList<IValue> args)
        {
            PromiseValue promise = new PromiseValue();
            try
            {
                IValue source = Arguments.Get(args, 0);
                IFunction? map = Arguments.IsMissing(args, 1) ? null : Arguments.Function(args, 1, "Array.fromAsync");
                List<IValue> result = new List<IValue>();
                if (source[SymbolValue.AsyncIterator] is IFunction asyncIterator)
                {
                    IValue iterator = asyncIterator.Call(source, Array.Empty<IValue>());
                    IFunction next = iterator[new StringValue("next")] as IFunction
                        ?? throw new ScriptException(new ErrorValue("TypeError", "The async iterator has no next method"));
                    StepAsync(iterator, next, map, result, promise);
                }
                else
                {
                    IEnumerator<IValue> items = (Iteration.IsIterable(source) || source is StringValue
                        ? Iteration.Values(source, ValueFormatter.FormatNested(source), "used with Array.fromAsync")
                        : ArrayLike(source)).GetEnumerator();
                    StepSync(items, map, result, promise);
                }
            }
            catch (Exception exception) when (exception is not StackOverflowException)
            {
                promise.Reject(ScriptException.ToValue(exception));
            }
            return promise;
        }

        private static IEnumerable<IValue> ArrayLike(IValue source)
        {
            long length = Operations.ToArithmetic(source[new StringValue("length")]).AsLong();
            for (long i = 0; i < length; i++) yield return source[new IntegerValue(i)];
        }

        private static void StepAsync(IValue iterator, IFunction next, IFunction? map, List<IValue> result, PromiseValue promise)
        {
            PromiseValue.From(next.Call(iterator, Array.Empty<IValue>())).Subscribe(step =>
            {
                try
                {
                    if (step[new StringValue("done")].AsBool())
                    {
                        promise.Resolve(new ListValue(result));
                        return;
                    }
                    Add(step[new StringValue("value")], map, result, promise, () => StepAsync(iterator, next, map, result, promise));
                }
                catch (Exception exception) when (exception is not StackOverflowException)
                {
                    promise.Reject(ScriptException.ToValue(exception));
                }
            }, promise.Reject);
        }

        private static void StepSync(IEnumerator<IValue> items, IFunction? map, List<IValue> result, PromiseValue promise)
        {
            try
            {
                if (!items.MoveNext())
                {
                    items.Dispose();
                    promise.Resolve(new ListValue(result));
                    return;
                }
                // An ordinary iterable's items are awaited before they're mapped.
                PromiseValue.From(items.Current).Subscribe(
                    item => Add(item, map, result, promise, () => StepSync(items, map, result, promise)),
                    reason => { items.Dispose(); promise.Reject(reason); });
            }
            catch (Exception exception) when (exception is not StackOverflowException)
            {
                items.Dispose();
                promise.Reject(ScriptException.ToValue(exception));
            }
        }

        private static void Add(IValue item, IFunction? map, List<IValue> result, PromiseValue promise, Action next)
        {
            if (map is null)
            {
                result.Add(item);
                next();
                return;
            }
            IValue mapped;
            try { mapped = map.Call(UndefinedValue.Instance, new[] { item, new IntegerValue(result.Count) }); }
            catch (Exception exception) when (exception is not StackOverflowException)
            {
                promise.Reject(ScriptException.ToValue(exception));
                return;
            }
            PromiseValue.From(mapped).Subscribe(value => { result.Add(value); next(); }, promise.Reject);
        }

        /// <summary><c>Promise.withResolvers()</c>: <c>{promise, resolve, reject}</c>, a new promise and the functions that settle it.</summary>
        public static IValue WithResolvers()
        {
            PromiseValue promise = new PromiseValue();
            (NativeFunction resolve, NativeFunction reject) = promise.ResolvingFunctions();
            ObjectValue result = Realm.NewObject();
            result[new StringValue("promise")] = promise;
            result[new StringValue("resolve")] = resolve;
            result[new StringValue("reject")] = reject;
            return result;
        }

        #endregion
    }
}

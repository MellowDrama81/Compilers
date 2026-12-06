using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

public static partial class ArrayMethods
{
    internal static IValue Of(IValue receiver, IReadOnlyList<IValue> args)
    {
        IValue result = CreateFrom(receiver, args.Count, arrayLike: true);
        for (int index = 0; index < args.Count; index++) DefineElement(result, index, args[index]);
        WriteLength(result, args.Count);
        return result;
    }

    internal static IValue From(IValue receiver, IReadOnlyList<IValue> args)
    {
        IValue source = Arguments.Get(args, 0);
        IFunction? map = Arguments.IsMissing(args, 1) ? null : Arguments.Function(args, 1, "Array.from");
        IValue thisArg = Arguments.Get(args, 2);
        IFunction? usingIterator = IteratorRecord.GetIteratorMethod(source, asynchronous: false);
        if (usingIterator is null)
        {
            IValue arrayLike = Conversions.ToObject(source);
            long length = ReadLength(arrayLike);
            IValue result = CreateFrom(receiver, length, arrayLike: true);
            for (long index = 0; index < length; index++)
                DefineElement(result, index, Mapped(map, thisArg, Read(arrayLike, ElementKey(index)), index));
            WriteLength(result, length);
            return result;
        }

        IValue output = CreateFrom(receiver, 0, arrayLike: false);
        IteratorRecord iterator = IteratorRecord.FromMethod(source, usingIterator);
        long next = 0;
        while (true)
        {
            if (next >= Operations.MaxExactInteger - 1)
            {
                iterator.CloseAfterThrow();
                CheckLength(next + 1);
            }
            if (!iterator.TryStep(out IValue value))
            {
                WriteLength(output, next);
                return output;
            }
            ScriptException? thrown = null;
            try { DefineElement(output, next, Mapped(map, thisArg, value, next)); }
            catch (ScriptException error) { thrown = error; }
            if (thrown is not null) throw iterator.CloseAndRethrow(thrown);
            next++;
        }
    }

    internal static PromiseValue FromAsync(IValue receiver, IReadOnlyList<IValue> args)
    {
        Slot<IValue> completion = new(UndefinedValue.Instance);
        return AsyncFunction.Start(Collect(), completion, Realm.Current);

        IEnumerable<Suspension> Collect()
        {
            IValue source = Arguments.Get(args, 0);
            IFunction? map = Arguments.IsMissing(args, 1) ? null : Arguments.Function(args, 1, "Array.fromAsync");
            IValue thisArg = Arguments.Get(args, 2);
            IFunction? asyncMethod = IteratorRecord.GetIteratorMethod(source, asynchronous: true);
            IFunction? syncMethod = asyncMethod is null ? IteratorRecord.GetIteratorMethod(source, asynchronous: false) : null;
            IteratorRecord? iterator = (asyncMethod ?? syncMethod) is IFunction method
                ? IteratorRecord.FromMethod(source, method, asyncFromSync: asyncMethod is null) : null;

            if (iterator is null)
            {
                IValue arrayLike = Conversions.ToObject(source);
                long length = ReadLength(arrayLike);
                IValue array = CreateFrom(receiver, length, arrayLike: true);
                for (long index = 0; index < length; index++)
                {
                    Suspension awaitItem = new(SuspensionKind.Await, Read(arrayLike, ElementKey(index)));
                    yield return awaitItem;
                    IValue value = awaitItem.Result();
                    if (map is not null)
                    {
                        Suspension awaitMapping = new(SuspensionKind.Await, Mapped(map, thisArg, value, index));
                        yield return awaitMapping;
                        value = awaitMapping.Result();
                    }
                    DefineElement(array, index, value);
                }
                WriteLength(array, length);
                completion.Value = array;
                yield break;
            }

            IValue result = CreateFrom(receiver, 0, arrayLike: false);
            Slot<IValue?> item = new(null);
            for (long index = 0; ; index++)
            {
                if (index >= Operations.MaxExactInteger - 1)
                {
                    foreach (Suspension pause in CloseIgnoringErrors(iterator)) yield return pause;
                    CheckLength(index + 1);
                }
                foreach (Suspension pause in iterator.StepAsync(item)) yield return pause;
                if (item.Value is null)
                {
                    WriteLength(result, index);
                    completion.Value = result;
                    yield break;
                }
                IValue mapped = item.Value;
                ScriptException? failure = null;
                if (map is not null)
                {
                    try { mapped = Mapped(map, thisArg, mapped, index); }
                    catch (ScriptException error) { failure = error; }
                    if (failure is null)
                    {
                        Suspension awaitMapped = new(SuspensionKind.Await, mapped);
                        yield return awaitMapped;
                        try { mapped = awaitMapped.Result(); }
                        catch (ScriptException error) { failure = error; }
                    }
                }
                if (failure is null)
                {
                    try { DefineElement(result, index, mapped); }
                    catch (ScriptException error) { failure = error; }
                }
                if (failure is not null)
                {
                    foreach (Suspension pause in CloseIgnoringErrors(iterator)) yield return pause;
                    throw failure;
                }
            }
        }
    }

    private static IEnumerable<Suspension> CloseIgnoringErrors(IteratorRecord iterator)
    {
        using IEnumerator<Suspension> close = iterator.CloseAsync().GetEnumerator();
        while (true)
        {
            try { if (!close.MoveNext()) yield break; }
            catch (ScriptException) { yield break; }
            yield return close.Current;
        }
    }

    private static IValue Mapped(IFunction? map, IValue thisArg, IValue value, long index) =>
        map is null ? value : map.Call(thisArg, [value, new IntegerValue(index)]);

    private static IValue CreateFrom(IValue receiver, long length, bool arrayLike) =>
        receiver is IFunction constructor && CallOperations.IsConstructor(constructor)
            ? CallOperations.Construct(constructor, arrayLike ? [new IntegerValue(length)] : [], constructor)
            : CreateArray(length);
}

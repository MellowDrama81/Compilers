using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Runtime;

/// <summary>Captures an iterator and its next method once, along with its completion state.</summary>
internal sealed class IteratorRecord
{
    private static readonly StringValue nextKey = new("next");
    private static readonly StringValue doneKey = new("done");
    private static readonly StringValue valueKey = new("value");
    private static readonly StringValue returnKey = new("return");
    private static readonly StringValue throwKey = new("throw");

    private readonly IValue iterator;
    private readonly IValue next;
    private readonly bool asyncFromSync;
    private bool done;

    private IteratorRecord(IValue iterator, bool asyncFromSync, bool readNext = true)
    {
        RequireObject(iterator);
        this.iterator = iterator;
        this.asyncFromSync = asyncFromSync;
        next = readNext ? PropertyAccess.Get(iterator, nextKey, iterator) : UndefinedValue.Instance;
    }

    public IValue Iterator => iterator;

    public static IteratorRecord Direct(IValue iterator) => new(iterator, asyncFromSync: false);

    internal static IFunction? GetIteratorMethod(IValue iterable, bool asynchronous)
    {
        if (Operations.IsNullish(iterable))
            throw EnvironmentRecord.Error("TypeError", "The value is not iterable");
        IValue method = PropertyAccess.Get(iterable, asynchronous ? SymbolValue.AsyncIterator : SymbolValue.Iterator, iterable);
        if (Operations.IsNullish(method)) return null;
        return method as IFunction ?? throw EnvironmentRecord.Error("TypeError", "The iterator method is not callable");
    }

    internal static IteratorRecord FromMethod(IValue iterable, IFunction method, bool asyncFromSync = false) =>
        new(method.Call(iterable, []), asyncFromSync);

    public static IteratorRecord Flatten(IValue source, bool allowString)
    {
        if (!PropertyAccess.IsObject(source) && !(allowString && source is StringValue or CharacterValue))
            throw EnvironmentRecord.Error("TypeError", "Expected an object or permitted string iterator");
        IValue method = PropertyAccess.Get(source, SymbolValue.Iterator, source);
        if (method is IFunction callable) return Direct(callable.Call(source, []));
        if (!Operations.IsNullish(method)) throw EnvironmentRecord.Error("TypeError", "The iterator method is not callable");
        return Direct(source);
    }

    public static void CloseAfterValidationError(IValue iterator) =>
        new IteratorRecord(iterator, asyncFromSync: false, readNext: false).CloseAfterThrow();

    public static IteratorRecord Open(IValue iterable, bool asynchronous = false)
    {
        if (Operations.IsNullish(iterable))
            throw EnvironmentRecord.Error("TypeError", "The value is not iterable");
        if (asynchronous)
        {
            IValue method = PropertyAccess.Get(iterable, SymbolValue.AsyncIterator, iterable);
            if (method is IFunction function) return new(function.Call(iterable, []), asyncFromSync: false);
            if (!Operations.IsNullish(method))
                throw EnvironmentRecord.Error("TypeError", "The async iterator method is not callable");
        }
        if (PropertyAccess.Get(iterable, SymbolValue.Iterator, iterable) is not IFunction sync)
            throw EnvironmentRecord.Error("TypeError", "The value is not iterable");
        return new(sync.Call(iterable, []), asyncFromSync: asynchronous);
    }

    public bool TryStep(out IValue value, bool readValue = true)
    {
        value = UndefinedValue.Instance;
        if (done) return false;
        // A failure while advancing marks the iterator done, so the consumer does not try to close it.
        done = true;
        IValue result = Invoke(ResumeKind.Next, [])!;
        RequireObject(result);
        if (IsComplete(result)) return false;
        if (readValue) value = ValueOf(result);
        done = false;
        return true;
    }

    public IEnumerable<Suspension> StepAsync(Slot<IValue?> item)
    {
        item.Value = null;
        if (done) yield break;
        done = true;
        Suspension awaited = new(SuspensionKind.Await, Invoke(ResumeKind.Next, [])!);
        yield return awaited;
        IValue result = awaited.Result();

        RequireObject(result);
        if (IsComplete(result)) yield break;
        item.Value = ValueOf(result);
        done = false;
    }

    public IValue? Invoke(ResumeKind kind, IReadOnlyList<IValue> arguments)
    {
        if (!asyncFromSync) return InvokeMethod(kind, arguments);
        PromiseValue promise = new();
        bool closeOnRejection = false;
        ScriptException? thrown = null;
        try
        {
            IValue? result = InvokeMethod(kind, arguments);
            if (result is null)
            {
                if (kind == ResumeKind.Throw)
                {
                    CloseUnderlying();
                    throw EnvironmentRecord.Error("TypeError", "The iterator has no throw method");
                }
                promise.Resolve(GeneratorValue.Result(arguments.Count > 0 ? arguments[0] : UndefinedValue.Instance, true));
                return promise;
            }
            RequireObject(result);
            bool complete = IsComplete(result);
            IValue value = ValueOf(result);
            closeOnRejection = !complete && kind != ResumeKind.Return;
            PromiseValue.From(value).Subscribe(
                unwrapped => promise.Resolve(GeneratorValue.Result(unwrapped, complete)),
                reason =>
                {
                    if (closeOnRejection) CloseUnderlyingAfterThrow();
                    promise.Reject(reason);
                });
        }
        catch (ScriptException error) { thrown = error; }
        // Closed after the .NET catch block, which runs at the depth of the throw.
        if (thrown is not null)
        {
            if (closeOnRejection) CloseUnderlyingAfterThrow();
            promise.Reject(thrown.Value);
        }
        return promise;
    }

    private IValue? InvokeMethod(ResumeKind kind, IReadOnlyList<IValue> arguments)
    {
        IValue method = kind == ResumeKind.Next ? next :
            PropertyAccess.Get(iterator, kind == ResumeKind.Return ? returnKey : throwKey, iterator);
        if (kind != ResumeKind.Next && Operations.IsNullish(method)) return null;
        if (method is not IFunction function)
            throw EnvironmentRecord.Error("TypeError", $"The iterator's {kind.ToString().ToLowerInvariant()} method is not callable");
        return function.Call(iterator, arguments);
    }

    public static bool IsComplete(IValue result) => PropertyAccess.Get(result, doneKey, result).AsBool();
    public static IValue ValueOf(IValue result) => PropertyAccess.Get(result, valueKey, result);

    public void Close()
    {
        if (done) return;
        done = true;
        CloseUnderlying();
    }

    public IEnumerable<Suspension> CloseAsync()
    {
        if (done) yield break;
        done = true;
        if (Invoke(ResumeKind.Return, []) is IValue returned)
        {
            Suspension awaitedResult = new(SuspensionKind.Await, returned);
            yield return awaitedResult;
            RequireObject(awaitedResult.Result());
        }
    }

    private void CloseUnderlying()
    {
        if (InvokeMethod(ResumeKind.Return, []) is IValue returned) RequireObject(returned);
    }

    private void CloseUnderlyingAfterThrow()
    {
        try { CloseUnderlying(); }
        catch (ScriptException) { /* Preserve the original rejection. */ }
    }

    public void CloseAfterThrow()
    {
        try { Close(); }
        catch (ScriptException) { /* The thrown completion takes precedence over closing errors. */ }
    }

    /// <summary>
    /// Closes the iterator after a throw completion, then rethrows it with its original stack trace. Call it after the
    /// .NET catch block that captured <paramref name="thrown"/>: a catch block runs before the frames above it unwind,
    /// so after stack exhaustion the iterator's return method could not run there. The result is never returned; it
    /// lets a caller write <c>throw iterator.CloseAndRethrow(thrown)</c>.
    /// </summary>
    public Exception CloseAndRethrow(ScriptException thrown)
    {
        CloseAfterThrow();
        ExceptionDispatchInfo.Throw(thrown);
        return thrown;
    }

    public static void RequireObject(IValue value)
    {
        if (!PropertyAccess.IsObject(value))
            throw EnvironmentRecord.Error("TypeError", "The iterator result is not an object");
    }
}

using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Coroutines
{
    /// <summary>
    /// Runs the body of an async function: straight away, up to its first <c>await</c>, then, each time the awaited
    /// promise settles, from there to the next. The promise it gives is resolved with what the body returns, or
    /// rejected with what it throws.
    /// </summary>
    internal sealed class AsyncFunction
    {
        private readonly IEnumerator<Suspension> steps;
        private readonly Context? scope;
        private readonly Slot<IValue>? completion;
        private readonly Realm? realm;
        private readonly PromiseValue promise = new PromiseValue();

        private AsyncFunction(IBlock body, Context scope)
        {
            this.scope = scope;
            steps = Resumable.Body(body, scope).GetEnumerator();
        }

        /// <summary>Starts running <paramref name="body"/> in <paramref name="scope"/>, giving the promise for its result.</summary>
        public static PromiseValue Start(IBlock body, Context scope)
        {
            AsyncFunction function = new AsyncFunction(body, scope);
            function.Step();
            return function.promise;
        }

        private AsyncFunction(IEnumerable<Suspension> body, Slot<IValue> completion, Realm realm)
        {
            this.completion = completion;
            this.realm = realm;
            steps = body.GetEnumerator();
        }

        internal static PromiseValue Start(IEnumerable<Suspension> body, Slot<IValue> completion, Realm realm)
        {
            AsyncFunction function = new AsyncFunction(body, completion, realm);
            function.Step();
            return function.promise;
        }

        private void Step()
        {
            using IDisposable? realmScope = realm?.Enter();
            bool more;
            try
            {
                StackGuard.Check();
                more = steps.MoveNext();
            }
            catch (Exception exception)
            {
                steps.Dispose();
                promise.Reject(ScriptException.ToValue(exception));
                return;
            }

            if (!more)
            {
                steps.Dispose();
                if (scope is { Jump: not Jump.None })
                    promise.Reject(new ErrorValue("Error", scope.UnhandledJumpMessage()));
                else
                    promise.Resolve(completion?.Value ?? scope?.Return ?? UndefinedValue.Instance);
                return;
            }

            Suspension suspension = steps.Current;
            if (suspension.Kind != SuspensionKind.Await)
            {
                steps.Dispose();
                promise.Reject(new ErrorValue("SyntaxError", "yield isn't supported in async functions"));
                return;
            }

            PromiseValue awaited;
            try { awaited = PromiseValue.From(suspension.Value); }
            catch (ScriptException error)
            {
                suspension.Resume(ResumeKind.Throw, error.Value);
                Step();
                return;
            }
            awaited.Subscribe(
                value => { suspension.Resume(ResumeKind.Next, value); Step(); },
                reason => { suspension.Resume(ResumeKind.Throw, reason); Step(); });
        }
    }
}

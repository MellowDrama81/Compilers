using Mellow.EcmaScript.Coroutines;

using Mellow.EcmaScript.Runtime;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// What calling an async generator function (<c>async function* f() { ... }</c>) gives: an async iterator, whose
    /// <c>next()</c>, <c>return()</c> and <c>throw()</c> each give a promise for <c>{value, done}</c>. The body can
    /// <c>await</c> as well as <c>yield</c>, and <c>for await</c> steps through it.
    /// </summary>
    /// <remarks>
    /// <para>Requests are queued, as in JavaScript: calling <c>next()</c> twice without waiting gives two promises, which
    /// settle in order, the second once the body has reached the <c>yield</c> after the first.</para>
    /// <para>A yielded promise is awaited first, so <c>yield fetchIt()</c> gives the result, not the promise. A rejected
    /// one is thrown at the <c>yield</c>, where the body can catch it. What the body returns is awaited too.</para>
    /// </remarks>
    public sealed class AsyncGeneratorValue : IValue
    {
        private enum State { NotStarted, SuspendedAtYield, Running, Finished }

        private sealed record Request(ResumeKind Kind, IValue Value, PromiseValue Promise);

        private static readonly NativeFunction next = Method("next", ResumeKind.Next);
        private static readonly NativeFunction returnMethod = Method("return", ResumeKind.Return);
        private static readonly NativeFunction throwMethod = Method("throw", ResumeKind.Throw);

        private readonly IEnumerator<Suspension> steps;
        private readonly Context? scope;
        private readonly Slot<IValue>? completion;
        private readonly Realm? realm;
        private readonly ScriptOrModule? origin;
        private readonly FunctionValue? function;
        private readonly Queue<Request> requests = new Queue<Request>();
        private State state = State.NotStarted;
        private Suspension? paused;

        /// <summary>Whether the request at the front of the queue is being worked on: the body is running or awaiting.</summary>
        private bool busy;

        internal AsyncGeneratorValue(FunctionValue function, Context scope)
        {
            this.function = function;
            this.scope = scope;
            steps = Resumable.Body(function.Body, scope).GetEnumerator();
        }

        internal AsyncGeneratorValue(IEnumerable<Suspension> body, Slot<IValue> completion, Realm realm, IValue prototype, ScriptOrModule? origin)
        {
            this.realm = realm;
            this.origin = origin;
            this.completion = completion;
            steps = body.GetEnumerator();
            OwnPropertyStore = new ObjectValue(prototype);
        }

        internal ObjectValue? OwnPropertyStore { get; }

        internal static void InitializePrototype(ObjectValue prototype, Realm realm)
        {
            foreach (NativeFunction method in new[] { next, returnMethod, throwMethod })
                prototype.DefineOwn(new StringValue(method.Name), method.InRealm(realm), enumerable: false);
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("AsyncGenerator"), false, false, true);
        }

        /// <summary>The async generator function that made it.</summary>
        public FunctionValue Function => function ?? throw new InvalidOperationException("This async generator was created by the standards runtime.");

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is ObjectValue store ? store.Get(key, this) : key is StringValue name ? name.Value switch
            {
                "next" => next,
                "return" => returnMethod,
                "throw" => throwMethod,
                _ => UndefinedValue.Instance,
            } : key == SymbolValue.AsyncIterator ? Iteration.ReturnThis : key == SymbolValue.ToStringTag ? new StringValue("AsyncGenerator") : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore?.TrySet(key, value, this) != true)
                    throw new ScriptException(new ErrorValue("TypeError", "An async generator's property could not be set"));
            }
        }

        private PromiseValue Enqueue(ResumeKind kind, IValue value)
        {
            PromiseValue promise = new PromiseValue();
            if (state == State.Finished && !busy && requests.Count == 0 && kind != ResumeKind.Return)
            {
                if (kind == ResumeKind.Throw) promise.Reject(value);
                else promise.Resolve(GeneratorValue.Result(UndefinedValue.Instance, true));
                return promise;
            }
            requests.Enqueue(new Request(kind, value, promise));
            if (!busy) Serve();
            return promise;
        }

        /// <summary>Works on the request at the front of the queue, if there is one and nothing is in progress.</summary>
        private void Serve()
        {
            while (!busy && requests.Count > 0)
            {
                Request request = requests.Peek();

                // Returning or throwing before the body has started finishes it without running any of it.
                if (state == State.NotStarted && request.Kind != ResumeKind.Next) Finish();

                if (state == State.Finished)
                {
                    switch (request.Kind)
                    {
                        case ResumeKind.Next:
                            Settle(GeneratorValue.Result(UndefinedValue.Instance, true));
                            break;
                        case ResumeKind.Throw:
                            SettleRejected(request.Value);
                            break;
                        default:
                            // return(value) awaits the value, as in JavaScript.
                            busy = true;
                            PromiseValue? awaitedReturn = null;
                            ScriptException? thrown = null;
                            try { awaitedReturn = PromiseValue.From(request.Value); }
                            catch (ScriptException error) { thrown = error; }
                            // Settled after the .NET catch block, which runs at the depth of the throw.
                            if (thrown is not null)
                            {
                                busy = false;
                                SettleRejected(thrown.Value);
                                break;
                            }
                            awaitedReturn!.Subscribe(
                                value => { busy = false; Settle(GeneratorValue.Result(value, true)); Serve(); },
                                reason => { busy = false; SettleRejected(reason); Serve(); });
                            return;
                    }
                    continue;
                }

                if (state == State.SuspendedAtYield) paused!.Resume(request.Kind, request.Value);
                busy = true;
                state = State.Running;
                Step(Realm.Current);
            }
        }

        /// <summary>Runs the body until it yields, returns, throws, or awaits something that hasn't settled.</summary>
        private void Step(Realm resumer)
        {
            ScriptOrModule? resumerOrigin = ScriptOrModule.Current;
            using IDisposable? realmScope = realm?.Enter();
            using var sourceScope = ScriptOrModule.EnterIfPresent(origin);
            bool more = false;
            GeneratorReturn? returned = null;
            Exception? failure = null;
            try
            {
                StackGuard.Check();
                more = steps.MoveNext();
            }
            catch (GeneratorReturn completed) { returned = completed; }
            catch (Exception exception) { failure = exception; }
            // Completion and rejection run after the .NET catch block, which runs at the depth of the throw. Serving the
            // next request can resume the generator.
            if (returned is not null)
            {
                Finish();
                using var source = ScriptOrModule.Enter(resumerOrigin);
                Complete(returned.Value, resumer);
                return;
            }
            if (failure is not null)
            {
                IValue reason = ScriptException.ToValue(failure);
                Finish();
                busy = false;
                using IDisposable scope = resumer.Enter();
                using var source = ScriptOrModule.Enter(resumerOrigin);
                SettleRejected(reason);
                Serve();
                return;
            }

            if (!more)
            {
                Finish();
                if (scope is { Jump: not Jump.None })
                {
                    busy = false;
                    SettleRejected(new ErrorValue("Error", scope.UnhandledJumpMessage()));
                    Serve();
                    return;
                }
                using var source = ScriptOrModule.Enter(resumerOrigin);
                Complete(completion?.Value ?? scope?.Return ?? UndefinedValue.Instance, resumer);
                return;
            }

            Suspension suspension = steps.Current;
            if (suspension.Kind == SuspensionKind.DelegatedYield)
            {
                using IDisposable scope = resumer.Enter();
                using var source = ScriptOrModule.Enter(resumerOrigin);
                Yield(suspension, suspension.Value);
                Serve();
                return;
            }

            PromiseValue? awaited = null;
            ScriptException? awaitError = null;
            try { awaited = PromiseValue.From(suspension.Value); }
            catch (ScriptException error) { awaitError = error; }
            if (awaitError is not null)
            {
                suspension.Resume(ResumeKind.Throw, awaitError.Value);
                using var source = ScriptOrModule.Enter(resumerOrigin);
                Step(resumer);
                return;
            }
            if (suspension.Kind == SuspensionKind.Await)
            {
                awaited!.Subscribe(
                    value => { suspension.Resume(ResumeKind.Next, value); Step(Realm.Current); },
                    reason => { suspension.Resume(ResumeKind.Throw, reason); Step(Realm.Current); });
                return;
            }

            // A yielded value is awaited first; a rejection is thrown at the yield.
            awaited!.Subscribe(
                value => { Yield(suspension, value); Serve(); },
                reason => { suspension.Resume(ResumeKind.Throw, reason); Step(Realm.Current); });
        }

        private void Yield(Suspension suspension, IValue value)
        {
            paused = suspension;
            state = State.SuspendedAtYield;
            busy = false;
            Settle(GeneratorValue.Result(value, false));
        }

        /// <summary>The body has returned <paramref name="value"/>, which is awaited before it's given as <c>{value, done: true}</c>.</summary>
        private void Complete(IValue value, Realm resumer)
        {
            if (realm is not null)
            {
                using IDisposable scope = resumer.Enter();
                busy = false;
                Settle(GeneratorValue.Result(value, true));
                Serve();
                return;
            }
            PromiseValue.From(value).Subscribe(
                result => { busy = false; Settle(GeneratorValue.Result(result, true)); Serve(); },
                reason => { busy = false; SettleRejected(reason); Serve(); });
        }

        private void Settle(IValue result)
        {
            // Resolving the result reads its then property. Reentrant requests are queued until that call returns.
            bool wasBusy = busy;
            busy = true;
            try { requests.Dequeue().Promise.ResolveInOwnRealm(result); }
            finally { busy = wasBusy; }
        }

        private void SettleRejected(IValue reason) => requests.Dequeue().Promise.RejectInOwnRealm(reason);

        private void Finish()
        {
            if (state == State.Finished) return;
            state = State.Finished;
            paused = null;
            steps.Dispose();
        }

        private static NativeFunction Method(string name, ResumeKind kind) =>
            new NativeFunction(name, (thisValue, args) => thisValue is AsyncGeneratorValue generator
                ? generator.Enqueue(kind, Arguments.Get(args, 0))
                : PromiseValue.Rejected(new ErrorValue("TypeError", $"{name} called on something that isn't an async generator")))
            { Arity = 1 };

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "[object AsyncGenerator]";
    }
}

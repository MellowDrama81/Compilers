using Mellow.EcmaScript.Coroutines;

using Mellow.EcmaScript.Runtime;

namespace Mellow.EcmaScript.Values
{
    using Mellow.EcmaScript.Operators;

    /// <summary>
    /// A promise, as in JavaScript: a value that may not be ready yet. It starts pending, and is later fulfilled with a
    /// value or rejected with a reason, once. <c>then</c>, <c>catch</c> and <c>finally</c> register callbacks, which run
    /// as jobs on the <see cref="EventLoop"/> after the current code finishes, never straight away.
    /// </summary>
    /// <remarks>
    /// Resolving a promise with another promise, or with an object that has a <c>then</c> method, makes it follow that
    /// one. A rejection that nothing handles by the time the jobs run out is thrown out of the program, as Node does.
    /// </remarks>
    public sealed class PromiseValue : IValue
    {
        private enum State { Pending, Fulfilled, Rejected }

        private static readonly NativeFunction thenMethod = Method("then", (promise, args) => promise.Then(Arguments.Get(args, 0), Arguments.Get(args, 1)));
        private static readonly NativeFunction catchMethod = Method("catch", (promise, args) => promise.Then(UndefinedValue.Instance, Arguments.Get(args, 0)));
        private static readonly NativeFunction finallyMethod = Method("finally", (promise, args) => promise.Finally(Arguments.Get(args, 0)));

        private State state = State.Pending;
        private IValue result = UndefinedValue.Instance;
        private sealed record Reaction(Action<IValue> Fulfilled, Action<IValue> Rejected, Realm? Realm,
            IFunction? FulfilledHandler = null, IFunction? RejectedHandler = null);
        private List<Reaction>? reactions = new();
        private readonly Realm? realm;

        public PromiseValue() : this(null) { }

        internal PromiseValue(IValue? prototype)
        {
            if (!Realm.Current.IsStandards) return;
            realm = Realm.Current;
            OwnPropertyStore = new ObjectValue(prototype ?? realm.PromisePrototype);
        }

        internal ObjectValue? OwnPropertyStore { get; }

        internal static void InitializePrototype(Realm realm, IFunction constructor)
        {
            ObjectValue prototype = realm.PromisePrototype;
            prototype.DefineDataProperty(new StringValue("constructor"), constructor, true, false, true);
            prototype.DefineDataProperty(new StringValue("then"), StandardMethod("then", 2, realm, (receiver, args) =>
                receiver is PromiseValue promise ? promise.ThenStandard(constructor, Arguments.Get(args, 0), Arguments.Get(args, 1))
                    : throw new ScriptException(new ErrorValue("TypeError", "The value is not a promise"))), true, false, true);
            prototype.DefineDataProperty(new StringValue("catch"), StandardMethod("catch", 1, realm, (receiver, args) =>
                PromiseCapability.InvokeThen(receiver, UndefinedValue.Instance, Arguments.Get(args, 0))), true, false, true);
            prototype.DefineDataProperty(new StringValue("finally"), StandardMethod("finally", 1, realm, (receiver, args) =>
                FinallyStandard(receiver, constructor, Arguments.Get(args, 0))), true, false, true);
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("Promise"), false, false, true);
        }

        private static NativeFunction StandardMethod(string name, int arity, Realm realm,
            Func<IValue, IReadOnlyList<IValue>, IValue> body) => new(name, (receiver, args) =>
        {
            using IDisposable scope = realm.Enter();
            return body(receiver, args);
        }) { Arity = arity, FunctionRealm = realm };

        private IValue ThenStandard(IFunction fallback, IValue fulfilled, IValue rejected)
        {
            PromiseCapability derived = PromiseCapability.Create(CallOperations.SpeciesConstructor(this, fallback));
            Subscribe(new Reaction(value => RunReaction(fulfilled, value, derived.Fulfill, derived.Fail),
                reason => RunReaction(rejected, reason, derived.Fail, derived.Fail, derived.Fulfill),
                null, fulfilled as IFunction, rejected as IFunction));
            return derived.Promise;
        }

        private static IValue FinallyStandard(IValue receiver, IFunction fallback, IValue callback)
        {
            if (!PropertyAccess.IsObject(receiver))
                throw new ScriptException(new ErrorValue("TypeError", "Promise.prototype.finally requires an object"));
            IValue constructor = CallOperations.SpeciesConstructor(receiver, fallback);
            if (callback is not IFunction function) return PromiseCapability.InvokeThen(receiver, callback, callback);
            Realm methodRealm = Realm.Current;
            NativeFunction fulfilled = new NativeFunction("", (_, args) => After(Arguments.Get(args, 0), false))
                { Arity = 1 }.InRealm(methodRealm);
            NativeFunction rejected = new NativeFunction("", (_, args) => After(Arguments.Get(args, 0), true))
                { Arity = 1 }.InRealm(methodRealm);
            return PromiseCapability.InvokeThen(receiver, fulfilled, rejected);

            IValue After(IValue value, bool throwing)
            {
                IValue next = PromiseCapability.ResolveWith(constructor, function.Call(UndefinedValue.Instance, []));
                NativeFunction restore = new NativeFunction("", (_, _) => throwing ? throw new ScriptException(value) : value)
                    .InRealm(methodRealm);
                return PromiseCapability.InvokeThen(next, restore);
            }
        }

        /// <summary>Set once resolve or reject has been called, even if the promise is still following another.</summary>
        private bool resolved;

        /// <summary>Whether anything has registered to hear about the outcome, so a rejection isn't unhandled.</summary>
        private bool handled;

        public bool IsPending => state == State.Pending;
        public bool IsFulfilled => state == State.Fulfilled;
        public bool IsRejected => state == State.Rejected;

        /// <summary>The value it was fulfilled with or the reason it was rejected with; <c>undefined</c> while pending.</summary>
        public IValue Result => result;

        /// <summary>A promise for <paramref name="value"/>: the value itself if it's a promise, or one fulfilled with it.</summary>
        public static PromiseValue From(IValue value)
        {
            if (Realm.Current.IntrinsicPromiseConstructor is IFunction constructor)
                return (PromiseValue)PromiseCapability.ResolveWith(constructor, value);
            if (value is PromiseValue promise) return promise;
            PromiseValue created = new PromiseValue();
            created.Resolve(value);
            return created;
        }

        public static PromiseValue Rejected(IValue reason)
        {
            PromiseValue created = new PromiseValue();
            created.Reject(reason);
            return created;
        }

        /// <summary>
        /// Resolves the promise: with a promise or thenable, it follows that; otherwise it's fulfilled with the value.
        /// Only the first resolve or reject counts.
        /// </summary>
        public void Resolve(IValue value)
        {
            if (resolved) return;
            resolved = true;

            if (ReferenceEquals(value, this))
            {
                Settle(State.Rejected, new ErrorValue("TypeError", "Chaining cycle detected for promise"));
                return;
            }

            if (realm is null && value is PromiseValue other)
            {
                EventLoop.Current.Enqueue(() => other.Subscribe(v => Settle(State.Fulfilled, v), r => Settle(State.Rejected, r)));
                return;
            }

            if (realm is not null ? PropertyAccess.IsObject(value) : value is ObjectValue or FunctionValue)
            {
                IValue then;
                try
                {
                    then = PropertyAccess.Get(value, new StringValue("then"), value);
                }
                catch (Exception exception)
                {
                    Settle(State.Rejected, ScriptException.ToValue(exception));
                    return;
                }

                if (then is IFunction thenFunction)
                {
                    Enqueue(() =>
                    {
                        (NativeFunction resolve, NativeFunction reject) = Follower();
                        Exception? failure = null;
                        try
                        {
                            thenFunction.Call(value, new IValue[] { resolve, reject });
                        }
                        catch (Exception exception) { failure = exception; }
                        // Rejected after the .NET catch block, which runs at the depth of the throw.
                        if (failure is not null) reject.Call(UndefinedValue.Instance, new[] { ScriptException.ToValue(failure) });
                    }, realm is null ? null : GetJobRealm(thenFunction));
                    return;
                }
            }

            Settle(State.Fulfilled, value);
        }

        public void Reject(IValue reason)
        {
            if (resolved) return;
            resolved = true;
            Settle(State.Rejected, reason);
        }

        internal void ResolveInOwnRealm(IValue value)
        {
            using IDisposable? scope = realm?.Enter();
            Resolve(value);
        }

        internal void RejectInOwnRealm(IValue reason)
        {
            using IDisposable? scope = realm?.Enter();
            Reject(reason);
        }

        /// <summary>
        /// The <c>resolve</c> and <c>reject</c> functions given to <c>new Promise((resolve, reject) => ...)</c>. Only the
        /// first call of either counts.
        /// </summary>
        internal (NativeFunction Resolve, NativeFunction Reject) ResolvingFunctions() =>
            (new NativeFunction(realm is null ? "resolve" : "", (thisValue, args) =>
             {
                 ResolveInOwnRealm(Arguments.Get(args, 0));
                 return UndefinedValue.Instance;
             }) { Arity = 1, FunctionRealm = realm },
             new NativeFunction(realm is null ? "reject" : "", (thisValue, args) =>
             {
                 RejectInOwnRealm(Arguments.Get(args, 0));
                 return UndefinedValue.Instance;
             }) { Arity = 1, FunctionRealm = realm });

        /// <summary>Functions that settle this promise directly, for a thenable it's following to call.</summary>
        private (NativeFunction Resolve, NativeFunction Reject) Follower()
        {
            Realm? jobRealm = realm is null ? null : Realm.Current;
            bool called = false;
            return (new NativeFunction(realm is null ? "resolve" : "", (thisValue, args) =>
                    {
                        if (called) return UndefinedValue.Instance;
                        called = true;
                        using IDisposable? scope = jobRealm?.Enter();
                        resolved = false;
                        Resolve(Arguments.Get(args, 0));
                        return UndefinedValue.Instance;
                    }) { Arity = 1, FunctionRealm = jobRealm },
                    new NativeFunction(realm is null ? "reject" : "", (thisValue, args) =>
                    {
                        if (called) return UndefinedValue.Instance;
                        called = true;
                        using IDisposable? scope = jobRealm?.Enter();
                        Settle(State.Rejected, Arguments.Get(args, 0));
                        return UndefinedValue.Instance;
                    }) { Arity = 1, FunctionRealm = jobRealm });
        }

        private void Settle(State outcome, IValue value)
        {
            if (state != State.Pending) return;
            state = outcome;
            result = value;
            List<Reaction> waiting = reactions!;
            reactions = null;
            foreach (Reaction reaction in waiting) Schedule(reaction);
            if (outcome == State.Rejected && !handled) EventLoop.Current.TrackRejection(this);
        }

        /// <summary>
        /// Registers callbacks for the outcome, which run as jobs once the promise settles (or soon, if it already has).
        /// This is what <c>then</c> and <c>await</c> use.
        /// </summary>
        internal void Subscribe(Action<IValue> fulfilled, Action<IValue> rejected) =>
            Subscribe(new Reaction(fulfilled, rejected, Realm.Current.IsStandards ? Realm.Current : null));

        private void Subscribe(Reaction reaction)
        {
            MarkHandled();
            if (state == State.Pending) reactions!.Add(reaction);
            else Schedule(reaction);
        }

        internal void MarkHandled()
        {
            if (handled) return;
            handled = true;
            if (state == State.Rejected) EventLoop.Current.ForgetRejection(this);
        }

        private void Schedule(Reaction reaction)
        {
            IValue value = result;
            bool fulfilled = state == State.Fulfilled;
            Action<IValue> callback = fulfilled ? reaction.Fulfilled : reaction.Rejected;
            IFunction? handler = fulfilled ? reaction.FulfilledHandler : reaction.RejectedHandler;
            Enqueue(() => callback(value), handler is null ? reaction.Realm : GetJobRealm(handler));
        }

        private static Realm GetJobRealm(IFunction handler)
        {
            try { return CallOperations.RealmOf(handler); }
            catch (ScriptException) { return Realm.Current; }
        }

        private static void Enqueue(Action callback, Realm? realm)
        {
            ScriptOrModule? origin = realm is null ? null : ScriptOrModule.Current;
            EventLoop.Current.Enqueue(() =>
            {
                using IDisposable? scope = realm?.Enter();
                using var sourceScope = ScriptOrModule.Enter(origin);
                callback();
            });
        }

        /// <summary><c>promise.then(onFulfilled, onRejected)</c>: a new promise for what the callback returns or throws.</summary>
        public PromiseValue Then(IValue onFulfilled, IValue onRejected)
        {
            PromiseValue derived = new PromiseValue();
            Subscribe(
                value => derived.Handle(onFulfilled, value, derived.Resolve),
                reason => derived.Handle(onRejected, reason, derived.Reject));
            return derived;
        }

        /// <summary>Calls <paramref name="callback"/> with <paramref name="value"/>, resolving with its result, or passes the value on if it isn't a function.</summary>
        private void Handle(IValue callback, IValue value, Action<IValue> passOn)
            => RunReaction(callback, value, passOn, Reject, Resolve);

        private static void RunReaction(IValue callback, IValue value, Action<IValue> passOn, Action<IValue> reject,
            Action<IValue>? resolve = null)
        {
            if (callback is not IFunction function)
            {
                passOn(value);
                return;
            }

            IValue returned = UndefinedValue.Instance;
            Exception? failure = null;
            try
            {
                returned = function.Call(UndefinedValue.Instance, new[] { value });
            }
            catch (Exception exception) { failure = exception; }
            // A derived promise's reject function may be script code, so it runs after the .NET catch block, which runs
            // at the depth of the throw.
            if (failure is not null) reject(ScriptException.ToValue(failure));
            else (resolve ?? passOn)(returned);
        }

        /// <summary>
        /// <c>promise.finally(callback)</c>: calls <c>callback()</c> either way, then passes on the original outcome,
        /// unless the callback throws or returns a promise that rejects.
        /// </summary>
        public PromiseValue Finally(IValue callback)
        {
            if (callback is not IFunction function) return Then(callback, callback);

            PromiseValue derived = new PromiseValue();
            void After(Action passOn)
            {
                IValue returned;
                try
                {
                    returned = function.Call(UndefinedValue.Instance, Array.Empty<IValue>());
                }
                catch (Exception exception)
                {
                    derived.Reject(ScriptException.ToValue(exception));
                    return;
                }
                From(returned).Subscribe(_ => passOn(), derived.Reject);
            }

            Subscribe(value => After(() => derived.Resolve(value)), reason => After(() => derived.Reject(reason)));
            return derived;
        }

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this) : key is StringValue name ? name.Value switch
            {
                "then" => thenMethod,
                "catch" => catchMethod,
                "finally" => finallyMethod,
                _ => UndefinedValue.Instance,
            } : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore?.TrySet(key, value, this) != true)
                    throw new ScriptException(new ErrorValue("TypeError", "A promise's property could not be set"));
            }
        }

        private static NativeFunction Method(string name, Func<PromiseValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(
                thisValue as PromiseValue ?? throw new ScriptException(new ErrorValue("TypeError", $"{name} called on something that isn't a promise")),
                args)) { Arity = name == "then" ? 2 : 1 };

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        /// <summary><c>Promise {&lt;pending&gt;}</c>, <c>Promise {1}</c> or <c>Promise {&lt;rejected&gt; Error: bad}</c>, as Node prints them.</summary>
        public override string ToString() => state switch
        {
            State.Pending => "Promise {<pending>}",
            State.Fulfilled => ValueFormatter.FormatContainer(this, "Promise {", "}", "Promise {...}", new[] { ValueFormatter.FormatNested(result) }),
            _ => ValueFormatter.FormatContainer(this, "Promise {<rejected> ", "}", "Promise {...}", new[] { ValueFormatter.FormatNested(result) }),
        };
    }
}

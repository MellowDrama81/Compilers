using Mellow.EcmaScript.Coroutines;

namespace Mellow.EcmaScript.Values
{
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
        private List<(Action<IValue> Fulfilled, Action<IValue> Rejected)>? reactions = new();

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

            if (value is PromiseValue other)
            {
                EventLoop.Current.Enqueue(() => other.Subscribe(v => Settle(State.Fulfilled, v), r => Settle(State.Rejected, r)));
                return;
            }

            if (value is ObjectValue or FunctionValue)
            {
                IValue then;
                try
                {
                    then = value[new StringValue("then")];
                }
                catch (Exception exception)
                {
                    Settle(State.Rejected, ScriptException.ToValue(exception));
                    return;
                }

                if (then is IFunction thenFunction)
                {
                    EventLoop.Current.Enqueue(() =>
                    {
                        (NativeFunction resolve, NativeFunction reject) = Follower();
                        try
                        {
                            thenFunction.Call(value, new IValue[] { resolve, reject });
                        }
                        catch (Exception exception)
                        {
                            reject.Call(UndefinedValue.Instance, new[] { ScriptException.ToValue(exception) });
                        }
                    });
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

        /// <summary>
        /// The <c>resolve</c> and <c>reject</c> functions given to <c>new Promise((resolve, reject) => ...)</c>. Only the
        /// first call of either counts.
        /// </summary>
        internal (NativeFunction Resolve, NativeFunction Reject) ResolvingFunctions() =>
            (new NativeFunction("resolve", (thisValue, args) => { Resolve(Arguments.Get(args, 0)); return UndefinedValue.Instance; }),
             new NativeFunction("reject", (thisValue, args) => { Reject(Arguments.Get(args, 0)); return UndefinedValue.Instance; }));

        /// <summary>Functions that settle this promise directly, for a thenable it's following to call.</summary>
        private (NativeFunction Resolve, NativeFunction Reject) Follower()
        {
            bool called = false;
            return (new NativeFunction("resolve", (thisValue, args) =>
                    {
                        if (called) return UndefinedValue.Instance;
                        called = true;
                        resolved = false;
                        Resolve(Arguments.Get(args, 0));
                        return UndefinedValue.Instance;
                    }),
                    new NativeFunction("reject", (thisValue, args) =>
                    {
                        if (called) return UndefinedValue.Instance;
                        called = true;
                        Settle(State.Rejected, Arguments.Get(args, 0));
                        return UndefinedValue.Instance;
                    }));
        }

        private void Settle(State outcome, IValue value)
        {
            if (state != State.Pending) return;
            state = outcome;
            result = value;
            List<(Action<IValue> Fulfilled, Action<IValue> Rejected)> waiting = reactions!;
            reactions = null;
            foreach ((Action<IValue> fulfilled, Action<IValue> rejected) in waiting)
                Schedule(fulfilled, rejected);
            if (outcome == State.Rejected && !handled) EventLoop.Current.TrackRejection(this);
        }

        /// <summary>
        /// Registers callbacks for the outcome, which run as jobs once the promise settles (or soon, if it already has).
        /// This is what <c>then</c> and <c>await</c> use.
        /// </summary>
        internal void Subscribe(Action<IValue> fulfilled, Action<IValue> rejected)
        {
            if (!handled)
            {
                handled = true;
                if (state == State.Rejected) EventLoop.Current.ForgetRejection(this);
            }

            if (state == State.Pending) reactions!.Add((fulfilled, rejected));
            else Schedule(fulfilled, rejected);
        }

        private void Schedule(Action<IValue> fulfilled, Action<IValue> rejected)
        {
            IValue value = result;
            EventLoop.Current.Enqueue(state == State.Fulfilled ? () => fulfilled(value) : () => rejected(value));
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
        {
            if (callback is not IFunction function)
            {
                passOn(value);
                return;
            }

            IValue returned;
            try
            {
                returned = function.Call(UndefinedValue.Instance, new[] { value });
            }
            catch (Exception exception)
            {
                Reject(ScriptException.ToValue(exception));
                return;
            }
            Resolve(returned);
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
            get => key is StringValue name ? name.Value switch
            {
                "then" => thenMethod,
                "catch" => catchMethod,
                "finally" => finallyMethod,
                _ => UndefinedValue.Instance,
            } : UndefinedValue.Instance;
            set => throw new Exception("A promise's properties can't be set");
        }

        private static NativeFunction Method(string name, Func<PromiseValue, IReadOnlyList<IValue>, IValue> implementation) =>
            new NativeFunction(name, (thisValue, args) => implementation(
                thisValue as PromiseValue ?? throw new ScriptException(new ErrorValue("TypeError", $"{name} called on something that isn't a promise")),
                args));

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

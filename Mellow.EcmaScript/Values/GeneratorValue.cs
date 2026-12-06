using Mellow.EcmaScript.Coroutines;

namespace Mellow.EcmaScript.Values
{
    using Mellow.EcmaScript.Runtime;

    /// <summary>
    /// What calling a generator function (<c>function* f() { ... }</c>) gives: an iterator whose <c>next()</c> runs the
    /// body until its next <c>yield</c>. It's iterable, so <c>for…of</c>, spread and destructuring can step through it.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><c>next(value)</c> continues the body, with <c>value</c> as the result of the paused <c>yield</c>, and gives
    /// <c>{value, done: false}</c> at the next <c>yield</c>, or <c>{value, done: true}</c> when the body returns.</item>
    /// <item><c>return(value)</c> finishes the generator as if the paused <c>yield</c> were a <c>return</c>, running any
    /// <c>finally</c> blocks; <c>throw(error)</c> throws <c>error</c> at the paused <c>yield</c>, where the body can catch it.</item>
    /// <item>A loop that stops early (<c>break</c>, <c>return</c>, an exception, or destructuring that needs no more
    /// items) calls <c>return()</c>, so the generator's <c>finally</c> blocks run, as in JavaScript.</item>
    /// </list>
    /// </remarks>
    public sealed class GeneratorValue : IIterable
    {
        private enum State { NotStarted, Paused, Running, Finished }

        private static readonly NativeFunction next = Method("next", ResumeKind.Next);
        private static readonly NativeFunction returnMethod = Method("return", ResumeKind.Return);
        private static readonly NativeFunction throwMethod = Method("throw", ResumeKind.Throw);

        private readonly IEnumerator<Suspension> steps;
        private readonly Context? scope;
        private readonly Slot<IValue>? completion;
        private readonly Realm? realm;
        private readonly ScriptOrModule? origin;
        private readonly FunctionValue? function;
        private State state = State.NotStarted;
        private Suspension? paused;

        internal GeneratorValue(FunctionValue function, Context scope)
        {
            this.function = function;
            this.scope = scope;
            steps = Resumable.Body(function.Body, scope).GetEnumerator();
        }

        internal GeneratorValue(IEnumerable<Suspension> body, Slot<IValue> completion, Realm realm, IValue prototype, ScriptOrModule? origin)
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
            prototype.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("Generator"), false, false, true);
        }

        /// <summary>The generator function that made it.</summary>
        public FunctionValue Function => function ?? throw new InvalidOperationException("This generator was created by the standards runtime.");

        /// <summary>Whether the body has returned or thrown, so <c>next()</c> only gives <c>{done: true}</c>.</summary>
        public bool IsFinished => state == State.Finished;

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is ObjectValue store ? store.Get(key, this) : key is StringValue name ? name.Value switch
            {
                "next" => next,
                "return" => returnMethod,
                "throw" => throwMethod,
                _ => Builtins.IteratorHelpers.Method(name.Value),
            } : key == SymbolValue.Iterator ? Iteration.ReturnThis : key == SymbolValue.ToStringTag ? new StringValue("Generator") : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore?.TrySet(key, value, this) != true)
                    throw new ScriptException(new ErrorValue("TypeError", "A generator's property could not be set"));
            }
        }

        /// <summary>Continues the body, giving what it yields or returns, and whether it has finished.</summary>
        internal (IValue Value, bool Done) Resume(ResumeKind kind, IValue value)
        {
            (IValue item, bool done, bool delegated) = ResumeCore(kind, value);
            return delegated ? (IteratorRecord.ValueOf(item), false) : (item, done);
        }

        private (IValue Value, bool Done, bool Delegated) ResumeCore(ResumeKind kind, IValue value)
        {
            if (state == State.Running)
                throw new ScriptException(new ErrorValue("TypeError", "Generator is already running"));
            using IDisposable? realmScope = realm?.Enter();
            switch (state)
            {
                case State.Finished:
                    return kind switch
                    {
                        ResumeKind.Throw => throw new ScriptException(value),
                        ResumeKind.Return => (value, true, false),
                        _ => (UndefinedValue.Instance, true, false),
                    };

                // Returning or throwing before the body has started finishes it without running any of it.
                case State.NotStarted when kind != ResumeKind.Next:
                    Finish();
                    return kind == ResumeKind.Return ? (value, true, false) : throw new ScriptException(value);

                case State.Paused:
                    paused!.Resume(kind, value);
                    break;
            }

            StackGuard.Check();
            using var sourceScope = ScriptOrModule.EnterIfPresent(origin);
            state = State.Running;
            bool more;
            try
            {
                more = steps.MoveNext();
            }
            catch (GeneratorReturn returned)
            {
                Finish();
                return (returned.Value, true, false);
            }
            catch
            {
                Finish();
                throw;
            }

            if (!more)
            {
                Finish();
                if (scope is { Jump: not Jump.None }) throw new Exception(scope.UnhandledJumpMessage());
                return (completion?.Value ?? scope?.Return ?? UndefinedValue.Instance, true, false);
            }

            paused = steps.Current;
            if (paused.Kind == SuspensionKind.Await)
            {
                Finish();
                throw new ScriptException(new ErrorValue("SyntaxError", "await is only valid in async functions and at the top level of a program"));
            }

            state = State.Paused;
            return (paused.Value, false, paused.Kind == SuspensionKind.DelegatedYield);
        }

        private void Finish()
        {
            state = State.Finished;
            paused = null;
            steps.Dispose();
        }

        /// <summary>The items, for <c>for…of</c>, spread and destructuring. Stopping early calls <c>return()</c>.</summary>
        public IEnumerable<IValue> Iterate()
        {
            try
            {
                while (true)
                {
                    (IValue value, bool done) = Resume(ResumeKind.Next, UndefinedValue.Instance);
                    if (done) yield break;
                    yield return value;
                }
            }
            finally
            {
                if (state == State.Paused) Resume(ResumeKind.Return, UndefinedValue.Instance);
            }
        }

        /// <summary><c>{value, done}</c>, as <c>next()</c>, <c>return()</c> and <c>throw()</c> give.</summary>
        internal static ObjectValue Result(IValue value, bool done)
        {
            ObjectValue result = Realm.NewObject();
            result[new StringValue("value")] = value;
            result[new StringValue("done")] = BooleanValue.From(done);
            return result;
        }

        private static NativeFunction Method(string name, ResumeKind kind) =>
            new NativeFunction(name, (thisValue, args) =>
            {
                GeneratorValue generator = thisValue as GeneratorValue
                    ?? throw new ScriptException(new ErrorValue("TypeError", $"{name} called on something that isn't a generator"));
                (IValue value, bool done, bool delegated) = generator.ResumeCore(kind, Arguments.Get(args, 0));
                if (delegated) return value;
                using IDisposable? resultScope = done ? null : generator.realm?.Enter();
                return Result(value, done);
            }) { Arity = 1 };

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "[object Generator]";
    }
}

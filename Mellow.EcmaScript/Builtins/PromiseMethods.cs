using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    using Mellow.EcmaScript.Runtime;

    /// <summary>
    /// <c>new Promise((resolve, reject) => ...)</c>, and <c>Promise.resolve</c>, <c>reject</c>, <c>all</c>,
    /// <c>allSettled</c>, <c>race</c> and <c>any</c>, as in JavaScript. Unlike the older built-ins, <c>Promise</c> needs
    /// <c>new</c>, as it does in JavaScript.
    /// </summary>
    internal sealed class PromiseConstructor : NativeFunction, IConstructor
    {
        public static PromiseConstructor Instance { get; } = new PromiseConstructor();

        private readonly Realm? realm;

        internal PromiseConstructor(Realm? realm = null)
            : base("Promise", (thisValue, args) => throw new ScriptException(new ErrorValue("TypeError", "Promise constructor cannot be invoked without 'new'")),
                realm is null ? Members() : StandardsMembers(realm))
        {
            this.realm = realm;
            FunctionRealm = realm;
            InstanceTest = value => value is PromiseValue;
            if (realm is null) return;
            Arity = 1;
            PrototypeObject = () => realm.PromisePrototype;
            realm.IntrinsicPromiseConstructor = this;
            PromiseValue.InitializePrototype(realm, this);
        }

        /// <summary>Runs the executor straight away with the new promise's <c>resolve</c> and <c>reject</c>; if it throws, the promise is rejected.</summary>
        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            using IDisposable? scope = realm?.Enter();
            if (Arguments.Get(arguments, 0) is not IFunction executor)
                throw new ScriptException(new ErrorValue("TypeError", $"Promise resolver {ValueFormatter.FormatNested(Arguments.Get(arguments, 0))} is not a function"));

            IValue? prototype = realm is null ? null : newTarget[new StringValue("prototype")];
            PromiseValue promise = new PromiseValue(PropertyAccess.IsObject(prototype) ? prototype :
                realm is null ? null : CallOperations.RealmOf(newTarget).PromisePrototype);
            (NativeFunction resolve, NativeFunction reject) = promise.ResolvingFunctions();
            try
            {
                executor.Call(UndefinedValue.Instance, new IValue[] { resolve, reject });
            }
            catch (Exception exception)
            {
                promise.Reject(ScriptException.ToValue(exception));
            }
            return promise;
        }

        private static IEnumerable<KeyValuePair<string, IValue>> Members() => new[]
        {
            Member("resolve", args => PromiseValue.From(Arguments.Get(args, 0))),
            Member("reject", args => PromiseValue.Rejected(Arguments.Get(args, 0))),
            Member("all", args => All(args, "all")),
            Member("allSettled", args => AllSettled(args)),
            Member("race", args => Race(args)),
            Member("any", args => Any(args)),
            Member("withResolvers", args => IteratorHelpers.WithResolvers()),
        };

        private static KeyValuePair<string, IValue> Member(string name, Func<IReadOnlyList<IValue>, IValue> implementation) =>
            new KeyValuePair<string, IValue>(name, new NativeFunction(name, (thisValue, args) => implementation(args)));

        private enum Combinator { All, AllSettled, Any, Race }

        private static IEnumerable<KeyValuePair<string, IValue>> StandardsMembers(Realm realm)
        {
            yield return Make("resolve", 1, (receiver, args) => PromiseCapability.ResolveWith(receiver, Arguments.Get(args, 0)));
            yield return Make("reject", 1, (receiver, args) =>
            {
                PromiseCapability capability = PromiseCapability.Create(receiver);
                capability.Fail(Arguments.Get(args, 0));
                return capability.Promise;
            });
            yield return Make("all", 1, (receiver, args) => Combine(receiver, Arguments.Get(args, 0), Combinator.All));
            yield return Make("allSettled", 1, (receiver, args) => Combine(receiver, Arguments.Get(args, 0), Combinator.AllSettled));
            yield return Make("any", 1, (receiver, args) => Combine(receiver, Arguments.Get(args, 0), Combinator.Any));
            yield return Make("race", 1, (receiver, args) => Combine(receiver, Arguments.Get(args, 0), Combinator.Race));
            yield return Make("withResolvers", 0, (receiver, _) =>
            {
                PromiseCapability capability = PromiseCapability.Create(receiver);
                ObjectValue result = Realm.NewObject();
                result.DefineOwn(new StringValue("promise"), capability.Promise);
                result.DefineOwn(new StringValue("resolve"), capability.Resolve);
                result.DefineOwn(new StringValue("reject"), capability.Reject);
                return result;
            });
            yield return Make("try", 1, (receiver, args) =>
            {
                PromiseCapability capability = PromiseCapability.Create(receiver);
                IValue value = UndefinedValue.Instance;
                ScriptException? thrown = null;
                try
                {
                    if (Arguments.Get(args, 0) is not IFunction callback)
                        throw EnvironmentRecord.Error("TypeError", "Promise.try requires a callable");
                    value = callback.Call(UndefinedValue.Instance, args.Skip(1).ToArray());
                }
                catch (ScriptException error) { thrown = error; }
                // Rejected after the .NET catch block, which runs at the depth of the throw: the capability's reject
                // function may be script code.
                if (thrown is not null) capability.Fail(thrown.Value);
                else capability.Fulfill(value);
                return capability.Promise;
            });

            KeyValuePair<string, IValue> Make(string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> body) =>
                new(name, new NativeFunction(name, (receiver, args) =>
                {
                    using IDisposable scope = realm.Enter();
                    return body(receiver, args);
                }) { Arity = arity, FunctionRealm = realm });
        }

        private static IValue Combine(IValue constructor, IValue iterable, Combinator mode)
        {
            PromiseCapability capability = PromiseCapability.Create(constructor);
            IteratorRecord? iterator = null;
            List<IValue> values = [];
            int remaining = 1;
            ScriptException? thrown = null;
            try
            {
                if (PropertyAccess.Get(constructor, new StringValue("resolve"), constructor) is not IFunction resolve)
                    throw EnvironmentRecord.Error("TypeError", "The promise constructor's resolve method is not callable");
                iterator = IteratorRecord.Open(iterable);
                while (iterator.TryStep(out IValue item))
                {
                    int index = values.Count;
                    if (mode != Combinator.Race) values.Add(UndefinedValue.Instance);
                    IValue promise = resolve.Call(constructor, [item]);
                    if (mode == Combinator.Race)
                        PromiseCapability.InvokeThen(promise, capability.Resolve, capability.Reject);
                    else
                    {
                        remaining++;
                        bool settled = false;
                        IFunction fulfilled = mode == Combinator.Any ? capability.Resolve : Element(fulfilled: true);
                        IFunction rejected = mode == Combinator.All ? capability.Reject : Element(fulfilled: false);
                        PromiseCapability.InvokeThen(promise, fulfilled, rejected);

                        NativeFunction Element(bool fulfilled) => new("", (_, args) =>
                        {
                            if (settled) return UndefinedValue.Instance;
                            settled = true;
                            IValue value = Arguments.Get(args, 0);
                            values[index] = mode == Combinator.AllSettled ? Outcome(fulfilled, value) : value;
                            FinishElement();
                            return UndefinedValue.Instance;
                        }) { Arity = 1 };
                    }
                }
                if (mode != Combinator.Race) FinishElement();
            }
            catch (ScriptException error) { thrown = error; }
            // Closed and rejected after the .NET catch block, which runs at the depth of the throw.
            if (thrown is not null)
            {
                iterator?.CloseAfterThrow();
                capability.Fail(thrown.Value);
            }
            return capability.Promise;

            void FinishElement()
            {
                if (--remaining != 0) return;
                ListValue list = new(values);
                if (mode != Combinator.Any)
                {
                    capability.Fulfill(list);
                    return;
                }
                ErrorValue aggregate = new("AggregateError", "All promises were rejected");
                ObjectOperations.Define(aggregate, new StringValue("errors"), new PropertyDescriptor(false, true, list, true));
                capability.Fail(aggregate);
            }
        }

        private static ObjectValue Outcome(bool fulfilled, IValue value)
        {
            ObjectValue result = Realm.NewObject();
            result.DefineOwn(new StringValue("status"), new StringValue(fulfilled ? "fulfilled" : "rejected"));
            result.DefineOwn(new StringValue(fulfilled ? "value" : "reason"), value);
            return result;
        }

        /// <summary>The promises for each item of the argument (anything iterable); items that aren't promises count as fulfilled.</summary>
        private static PromiseValue[] Promises(IReadOnlyList<IValue> args, string method) =>
            Iteration.Values(Arguments.Get(args, 0), ValueFormatter.FormatNested(Arguments.Get(args, 0)), $"passed to Promise.{method}")
                .Select(PromiseValue.From).ToArray();

        /// <summary>Fulfilled with a list of every value, in order, once all are; rejected as soon as one is.</summary>
        private static IValue All(IReadOnlyList<IValue> args, string method)
        {
            PromiseValue[] promises = Promises(args, method);
            PromiseValue result = new PromiseValue();
            IValue[] values = new IValue[promises.Length];
            int remaining = promises.Length;
            if (remaining == 0) result.Resolve(new ListValue(values));

            for (int i = 0; i < promises.Length; i++)
            {
                int index = i;
                promises[i].Subscribe(value =>
                {
                    values[index] = value;
                    if (--remaining == 0) result.Resolve(new ListValue(values));
                }, result.Reject);
            }
            return result;
        }

        /// <summary>Fulfilled, once every promise has settled, with a list of <c>{status, value}</c> or <c>{status, reason}</c> objects.</summary>
        private static IValue AllSettled(IReadOnlyList<IValue> args)
        {
            PromiseValue[] promises = Promises(args, "allSettled");
            PromiseValue result = new PromiseValue();
            IValue[] outcomes = new IValue[promises.Length];
            int remaining = promises.Length;
            if (remaining == 0) result.Resolve(new ListValue(outcomes));

            for (int i = 0; i < promises.Length; i++)
            {
                int index = i;
                void Settled(string status, string key, IValue value)
                {
                    ObjectValue outcome = Realm.NewObject();
                    outcome[new StringValue("status")] = new StringValue(status);
                    outcome[new StringValue(key)] = value;
                    outcomes[index] = outcome;
                    if (--remaining == 0) result.Resolve(new ListValue(outcomes));
                }
                promises[i].Subscribe(value => Settled("fulfilled", "value", value), reason => Settled("rejected", "reason", reason));
            }
            return result;
        }

        /// <summary>Settles the same way as the first promise to settle.</summary>
        private static IValue Race(IReadOnlyList<IValue> args)
        {
            PromiseValue result = new PromiseValue();
            foreach (PromiseValue promise in Promises(args, "race"))
                promise.Subscribe(result.Resolve, result.Reject);
            return result;
        }

        /// <summary>Fulfilled as soon as one promise is; rejected with an <c>AggregateError</c> of every reason if they all are.</summary>
        private static IValue Any(IReadOnlyList<IValue> args)
        {
            PromiseValue[] promises = Promises(args, "any");
            PromiseValue result = new PromiseValue();
            IValue[] reasons = new IValue[promises.Length];
            int remaining = promises.Length;

            void RejectAll()
            {
                ErrorValue error = new ErrorValue("AggregateError", "All promises were rejected");
                error[new StringValue("errors")] = new ListValue(reasons);
                result.Reject(error);
            }

            if (remaining == 0) RejectAll();
            for (int i = 0; i < promises.Length; i++)
            {
                int index = i;
                promises[i].Subscribe(result.Resolve, reason =>
                {
                    reasons[index] = reason;
                    if (--remaining == 0) RejectAll();
                });
            }
            return result;
        }
    }

    /// <summary>
    /// <c>setTimeout</c>, <c>setInterval</c>, <c>clearTimeout</c>, <c>clearInterval</c> and <c>queueMicrotask</c>. The
    /// timers only work when the host has turned them on (<see cref="EventLoop.UseTimers"/>).
    /// </summary>
    internal static class TimerMethods
    {
        public static NativeFunction SetTimeout { get; } = Timer("setTimeout", repeat: false);
        public static NativeFunction SetInterval { get; } = Timer("setInterval", repeat: true);
        public static NativeFunction ClearTimeout { get; } = Clear("clearTimeout");
        public static NativeFunction ClearInterval { get; } = Clear("clearInterval");

        /// <summary><c>queueMicrotask(callback)</c>: runs the callback as a job, after the current code, as promise callbacks do.</summary>
        public static NativeFunction QueueMicrotask { get; } = new NativeFunction("queueMicrotask", (thisValue, args) =>
        {
            IFunction callback = Arguments.Function(args, 0, "queueMicrotask");
            EventLoop.Current.Enqueue(() => callback.Call(UndefinedValue.Instance, Array.Empty<IValue>()));
            return UndefinedValue.Instance;
        });

        /// <summary><c>setTimeout(callback, delay = 0, ...args)</c>: calls the callback with <c>args</c> once <c>delay</c> milliseconds have passed, giving an id.</summary>
        private static NativeFunction Timer(string name, bool repeat) => new NativeFunction(name, (thisValue, args) =>
        {
            IFunction callback = Arguments.Function(args, 0, name);
            double delay = Arguments.IsMissing(args, 1) ? 0 : Operators.Operations.AsDouble(Arguments.Get(args, 1));
            return new IntegerValue(EventLoop.Current.AddTimer(callback, delay, args.Skip(2).ToArray(), repeat));
        });

        private static NativeFunction Clear(string name) => new NativeFunction(name, (thisValue, args) =>
        {
            if (Arguments.Get(args, 0) is IntegerValue id) EventLoop.Current.ClearTimer(id.Value);
            return UndefinedValue.Instance;
        });
    }
}

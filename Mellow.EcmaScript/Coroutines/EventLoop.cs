using System.Diagnostics;
using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// Runs the jobs that promises and timers schedule. Each program gets its own: when a program's code has finished,
    /// its jobs run (promise callbacks and the code after each <c>await</c>), then any due timers, until there's
    /// nothing left to do, before <see cref="Interpreter.Run"/> returns. So a program's asynchronous work is always
    /// finished, or failed, by the time the host gets its result.
    /// </summary>
    /// <remarks>
    /// <para>Promise jobs run in the order they were scheduled, before any timer, as JavaScript's microtasks do.</para>
    /// <para>Timers (<c>setTimeout</c>, <c>setInterval</c>) are off unless the host turns them on with
    /// <see cref="UseTimers"/>, because a program that waits for one makes <see cref="Interpreter.Run"/> wait in real
    /// time, and one with an interval that's never cleared would never finish.</para>
    /// <para>A promise that's rejected with nothing to handle it, once the jobs have run out, fails the program with
    /// its reason, as an unhandled rejection does in Node.</para>
    /// </remarks>
    public sealed class EventLoop
    {
        [ThreadStatic]
        private static EventLoop? current;

        private static readonly AsyncLocal<bool> timersEnabled = new AsyncLocal<bool>();

        private readonly ConcurrentQueue<Action> jobs = new();
        private readonly HashSet<IValue> keptObjects = new(ReferenceEqualityComparer.Instance);
        private readonly List<WeakReference<Builtins.FinalizationRegistryValue>> finalizationRegistries = [];
        private readonly object externalJobs = new();
        private int pendingExternalJobs;
        private readonly List<PromiseValue> unhandled = new List<PromiseValue>();
        private readonly SortedDictionary<(long Due, long Id), Timer> timers = new SortedDictionary<(long, long), Timer>();
        private readonly Dictionary<long, (long Due, long Id)> timerKeys = new Dictionary<long, (long, long)>();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private long nextTimerId = 1;
        private readonly bool reportUnhandledRejections;

        public EventLoop() : this(true, true) { }

        private EventLoop(bool reportUnhandledRejections, bool canBlock)
        {
            this.reportUnhandledRejections = reportUnhandledRejections;
            CanBlock = canBlock;
        }

        internal bool CanBlock { get; }

        /// <summary>The loop the current program schedules its jobs on.</summary>
        internal static EventLoop Current => current ??= new EventLoop();

        /// <summary>Whether timers are on for the current flow of execution (see <see cref="UseTimers"/>).</summary>
        public static bool TimersEnabled => timersEnabled.Value;

        /// <summary>
        /// Turns timers on until the result is disposed, so scripts can use <c>setTimeout</c> and <c>setInterval</c>.
        /// Like <see cref="DateValue.UseTimeZone"/>, the setting follows the current thread and its async continuations.
        /// </summary>
        public static IDisposable UseTimers()
        {
            bool previous = timersEnabled.Value;
            timersEnabled.Value = true;
            return new Scope(() => timersEnabled.Value = previous);
        }

        /// <summary>
        /// Runs any jobs waiting on the current thread: for a host that calls script functions (an async function, a
        /// promise's <c>then</c>) directly rather than through <see cref="Interpreter.Run"/>.
        /// </summary>
        public static void RunPendingJobs() => Current.RunUntilIdle();

        /// <summary>Gives the code that follows its own loop, so its jobs can't mix with another program's.</summary>
        internal static IDisposable Begin(bool reportUnhandledRejections = true, bool canBlock = true)
        {
            return new EventLoop(reportUnhandledRejections, canBlock).Enter();
        }

        internal IDisposable Enter()
        {
            EventLoop? previous = current;
            current = this;
            return new Scope(() => current = previous);
        }

        internal void Enqueue(Action job) => jobs.Enqueue(job);

        internal void KeepObject(IValue value) => keptObjects.Add(value);

        internal void TrackFinalization(Builtins.FinalizationRegistryValue registry) => finalizationRegistries.Add(new(registry));

        internal void TrackExternalJob()
        {
            lock (externalJobs) pendingExternalJobs++;
        }

        internal void CompleteExternalJob(Action job)
        {
            lock (externalJobs)
            {
                Enqueue(job);
                pendingExternalJobs--;
                Monitor.PulseAll(externalJobs);
            }
        }

        internal void RunUntilExternalJobsComplete(Func<bool> finished)
        {
            while (!finished())
            {
                RunUntilIdle(finished);
                if (finished()) return;
                lock (externalJobs)
                {
                    if (!jobs.IsEmpty) continue;
                    if (pendingExternalJobs == 0) return;
                    Monitor.Wait(externalJobs);
                }
            }
        }

        internal void TrackRejection(PromiseValue promise) => unhandled.Add(promise);

        internal void ForgetRejection(PromiseValue promise) => unhandled.Remove(promise);

        /// <summary>Runs promise jobs until there are none, then fails if a rejection went unhandled.</summary>
        private void RunJobs()
        {
            int depth = CallStack.Depth;
            while (jobs.TryDequeue(out Action? job))
            {
                try { job(); }
                finally
                {
                    keptObjects.Clear();
                    // A job that caught an exception may have left the calls it unwound on the call stack.
                    CallStack.TrimTo(depth);
                }
            }

            if (unhandled.Count > 0)
            {
                PromiseValue first = unhandled[0];
                unhandled.Clear();
                if (reportUnhandledRejections) throw new ScriptException(first.Result);
            }
        }

        /// <summary>Runs promise jobs, then timers in order of when they're due (waiting for them), until there's nothing left.</summary>
        internal void RunUntilIdle(Func<bool>? finished = null)
        {
            keptObjects.Clear();
            ScriptException? cleanupError = null;
            HashSet<Builtins.FinalizationRegistryValue>? failedCleanups = null;
            while (true)
            {
                RunJobs();
                foreach (WeakReference<Builtins.FinalizationRegistryValue> reference in finalizationRegistries.ToArray())
                {
                    if (!reference.TryGetTarget(out Builtins.FinalizationRegistryValue? registry)) finalizationRegistries.Remove(reference);
                    else if (failedCleanups?.Contains(registry) != true && registry.HasCollectedRegistrations)
                    {
                        Enqueue(() =>
                        {
                            try { registry.Cleanup(); }
                            catch (ScriptException exception)
                            {
                                // Report the abrupt completion to the host after draining ready jobs.
                                cleanupError ??= exception;
                                (failedCleanups ??= []).Add(registry);
                            }
                        });
                    }
                }
                if (!jobs.IsEmpty) continue;
                if (cleanupError is not null) ExceptionDispatchInfo.Throw(cleanupError);
                if (finished?.Invoke() == true || timers.Count == 0) return;
                KeyValuePair<(long Due, long Id), Timer> next = timers.First();
                long wait = next.Key.Due - clock.ElapsedMilliseconds;
                if (wait > 0)
                {
                    lock (externalJobs)
                        if (jobs.IsEmpty) Monitor.Wait(externalJobs, (int)Math.Min(wait, int.MaxValue));
                    continue;
                }

                timers.Remove(next.Key);
                timerKeys.Remove(next.Key.Id);
                Timer timer = next.Value;
                if (timer.Interval is long interval) Schedule(next.Key.Id, Math.Max(next.Key.Due + interval, clock.ElapsedMilliseconds), timer);

                try { timer.Callback.Call(UndefinedValue.Instance, timer.Arguments); }
                finally { keptObjects.Clear(); }
            }
        }

        /// <summary>Schedules a timer, giving its id. A delay that isn't a positive number counts as 0.</summary>
        internal long AddTimer(IFunction callback, double delay, IReadOnlyList<IValue> arguments, bool repeat)
        {
            if (!TimersEnabled)
                throw new ScriptException(new ErrorValue("Error", "Timers are turned off; the host can turn them on with EventLoop.UseTimers()"));

            long milliseconds = double.IsFinite(delay) && delay > 0 ? (long)Math.Min(delay, int.MaxValue) : 0;
            long id = nextTimerId++;
            Schedule(id, clock.ElapsedMilliseconds + milliseconds, new Timer(callback, arguments.ToArray(), repeat ? Math.Max(milliseconds, 1) : null));
            return id;
        }

        private void Schedule(long id, long due, Timer timer)
        {
            timers.Add((due, id), timer);
            timerKeys[id] = (due, id);
        }

        /// <summary>Cancels a timer, if it's still waiting or repeating. An unknown id is ignored.</summary>
        internal void ClearTimer(long id)
        {
            if (timerKeys.Remove(id, out (long Due, long Id) key)) timers.Remove(key);
        }

        private sealed record Timer(IFunction Callback, IValue[] Arguments, long? Interval);

        private sealed class Scope : IDisposable
        {
            private Action? restore;

            public Scope(Action restore) => this.restore = restore;

            public void Dispose()
            {
                restore?.Invoke();
                restore = null;
            }
        }
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using Mellow.EcmaScript;
using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

internal sealed class TestAgents : IDisposable
{
    private readonly List<Agent> agents = [];
    private readonly ConcurrentQueue<StringValue> reports = new();
    private readonly ConcurrentQueue<Exception> failures = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();

    internal ObjectValue CreateHost(IValue objectPrototype)
    {
        ObjectValue host = CreateCommon(objectPrototype);
        Add(host, "start", args =>
        {
            string source = Arguments.Get(args, 0).AsString();
            Agent agent = new();
            agent.Thread = new Thread(() => Run(source, agent)) { IsBackground = true };
            agents.Add(agent);
            agent.Thread.Start();
            lock (agent.Messages)
                while (!agent.Running) Monitor.Wait(agent.Messages);
            CheckFailure();
            return UndefinedValue.Instance;
        });
        Add(host, "broadcast", args =>
        {
            if (Arguments.Get(args, 0) is not ArrayBufferValue { IsShared: true } buffer)
                throw BinaryData.TypeError("The broadcast requires a SharedArrayBuffer");
            IValue argument = Arguments.Get(args, 1);
            IValue id = argument is BigIntValue ? argument : new IntegerValue(Operations.ToInt32(argument));
            foreach (Agent agent in agents)
            {
                lock (agent.Messages)
                {
                    if (agent.Finished) continue;
                    agent.Messages.Enqueue((buffer, id));
                    Monitor.PulseAll(agent.Messages);
                }
            }
            foreach (Agent agent in agents)
                lock (agent.Messages)
                    while (!agent.Finished && agent.Messages.Count != 0) Monitor.Wait(agent.Messages);
            CheckFailure();
            return UndefinedValue.Instance;
        });
        Add(host, "getReport", _ =>
        {
            CheckFailure();
            return reports.TryDequeue(out StringValue? report) ? report : NullValue.Instance;
        });
        return host;
    }

    private ObjectValue CreateCommon(IValue objectPrototype)
    {
        ObjectValue host = new(objectPrototype);
        Add(host, "sleep", args =>
        {
            double time = Operations.ToArithmetic(Arguments.Get(args, 0)).AsDouble();
            Thread.Sleep(double.IsNaN(time) ? 0 : (int)Math.Clamp(time, 0, int.MaxValue));
            return UndefinedValue.Instance;
        });
        Add(host, "monotonicNow", _ => new NumberValue(clock.Elapsed.TotalMilliseconds));
        return host;
    }

    private void Run(string source, Agent agent)
    {
        try
        {
            using IDisposable eval = Interpreter.AllowEval();
            using IDisposable timers = EventLoop.UseTimers();
            using IDisposable loop = EventLoop.Begin(reportUnhandledRejections: false, canBlock: true);
            EcmaScriptRuntime runtime = new();
            ObjectValue api = new(runtime.GlobalObject.Prototype);
            ObjectValue host = CreateCommon(api.Prototype);
            api.DefineOwn(new StringValue("agent"), host);
            runtime.GlobalObject.DefineOwn(new StringValue("$262"), api, enumerable: false);
            Add(host, "receiveBroadcast", args =>
            {
                IFunction callback = Arguments.Function(args, 0, "receiveBroadcast");
                (ArrayBufferValue Buffer, IValue Id) message;
                lock (agent.Messages)
                {
                    while (agent.Messages.Count == 0) Monitor.Wait(agent.Messages);
                    message = agent.Messages.Dequeue();
                    Monitor.PulseAll(agent.Messages);
                }
                return callback.Call(UndefinedValue.Instance, [message.Buffer.Share(), message.Id]);
            });
            Add(host, "report", args =>
            {
                reports.Enqueue(new StringValue(Arguments.Get(args, 0).AsString()));
                return UndefinedValue.Instance;
            });
            Add(host, "leaving", _ =>
            {
                agent.Leaving = true;
                return UndefinedValue.Instance;
            });
            SignalRunning(agent);
            runtime.EvaluateHostScript(new StringValue(source));
            EventLoop.Current.RunUntilExternalJobsComplete(() => agent.Leaving);
        }
        catch (ThreadInterruptedException) { }
        catch (Exception exception) { failures.Enqueue(exception); }
        finally
        {
            lock (agent.Messages)
            {
                agent.Running = true;
                agent.Finished = true;
                Monitor.PulseAll(agent.Messages);
            }
        }
    }

    private static void SignalRunning(Agent agent)
    {
        lock (agent.Messages)
        {
            agent.Running = true;
            Monitor.PulseAll(agent.Messages);
        }
    }

    internal void CheckFailure()
    {
        if (failures.TryPeek(out Exception? failure))
            throw new ScriptException(new ErrorValue("Error", $"Concurrent test agent failed: {failure.Message}"));
    }

    private static void Add(ObjectValue host, string name, Func<IReadOnlyList<IValue>, IValue> invoke) =>
        host.DefineOwn(new StringValue(name), new NativeFunction(name, (_, args) => invoke(args)), enumerable: false);

    public void Dispose()
    {
        foreach (Agent agent in agents)
        {
            if (!agent.Thread.Join(20))
            {
                agent.Thread.Interrupt();
                agent.Thread.Join(20);
            }
        }
    }

    private sealed class Agent
    {
        internal Queue<(ArrayBufferValue Buffer, IValue Id)> Messages { get; } = new();
        internal Thread Thread { get; set; } = null!;
        internal bool Running { get; set; }
        internal bool Finished { get; set; }
        internal bool Leaving { get; set; }
    }
}

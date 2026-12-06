using System.Text;
using System.Text.Json;
using Mellow.Compilers;
using Mellow.EcmaScript;
using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--standards-runtime")
{
    Console.Error.WriteLine("Usage: Mellow.EcmaScript.Test262 <Test262 checkout> [--standards-runtime]");
    return 2;
}

JsonSerializerOptions json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
void Write(Observation observation) => Console.WriteLine(JsonSerializer.Serialize(observation, json));

TestHost host = new TestHost(Path.GetFullPath(args[0]), Write, standardsRuntime: args.Length == 2);
while (Console.ReadLine() is string line)
{
    Request request = JsonSerializer.Deserialize<Request>(line, json)
        ?? throw new InvalidDataException("Missing test request");
    Write(host.Run(request));
}
return 0;

internal sealed record Request(string File, string Source, string Mode, string[] Includes, bool Async,
    string? HarnessBlocker = null, bool SyntaxOnly = false, bool ConstructorSyntax = false, bool CanBlock = true,
    bool FullDetail = false);

internal sealed record Observation(string Stage, string? Error = null, string? Detail = null);

internal sealed class TestHost(string suite, Action<Observation> progress, bool standardsRuntime)
{
    private readonly Dictionary<string, (Block? Program, Observation? Failure)> harness = new();
    private readonly Dictionary<string, ScriptRoot> standardsHarness = new();

    public Observation Run(Request request)
    {
        fullDetail = request.FullDetail;
        string source = request.Mode == "strict" ? "\"use strict\";\n" + request.Source : request.Source;
        if (request.ConstructorSyntax)
        {
            try
            {
                if (request.Mode == "module") EcmaScriptParser.ParseModule(source, request.File);
                else EcmaScriptParser.ParseScript(source, request.File);
                return new Observation("complete");
            }
            catch (Exception exception)
            {
                return Describe("parse", exception);
            }
        }

        if (standardsRuntime) return RunStandards(request, source);

        using IDisposable realm = Realm.Begin();
        using IDisposable loop = EventLoop.Begin();
        using IDisposable eval = Interpreter.AllowEval();
        string? completion = null;
        GlobalObject global = Realm.Current.Global;
        global.DefineHostBinding("print", new NativeFunction("print", (_, arguments) =>
        {
            if (arguments.FirstOrDefault() is StringValue value &&
                (value.Value == "Test262:AsyncTestComplete" || value.Value.StartsWith("Test262:AsyncTestFailure:", StringComparison.Ordinal)))
            {
                if (completion is not null) completion = "Test262:AsyncTestFailure: duplicate completion";
                else completion = value.Value;
            }
            return UndefinedValue.Instance;
        }));
        ObjectValue testApi = Realm.NewObject();
        testApi.DefineOwn(new StringValue("global"), global);
        testApi.DefineOwn(new StringValue("gc"), new NativeFunction("gc", (_, _) =>
        {
            GC.Collect();
            return UndefinedValue.Instance;
        }));
        global.DefineHostBinding("$262", testApi);

        int stackDepth = CallStack.Depth;
        string stage = "read";
        try
        {
            // Observe entry-point parse errors independently of the harness and module evaluation.
            stage = "parse";
            Block program = Interpreter.Parse(source);
            if (request.SyntaxOnly || request.Mode == "harness-parse") return new Observation("complete");
            if (request.HarnessBlocker is not null)
                return new Observation("harness-blocked", Detail: request.HarnessBlocker);

            stage = "harness";
            Context harnessScope = new Context(thisValue: global);
            foreach (string file in request.Includes)
            {
                progress(new Observation("start-include", Detail: file));
                Observation? failure = LoadInclude(file, harnessScope);
                if (failure is not null) return failure;
            }

            ModuleLoader modules = new ModuleLoader(file =>
            {
                if (file == request.File) return source;
                string path = SuitePath(file);
                return File.Exists(path) ? ReadSource(path) : null;
            })
            {
                ResolveSpecifier = (specifier, referrer) =>
                {
                    if (referrer is null && specifier == request.File) return specifier;
                    string parent = Path.GetDirectoryName(referrer ?? request.File)!;
                    string path = SuitePath(Path.Combine(parent, specifier));
                    return Path.GetRelativePath(suite, path).Replace('\\', '/');
                },
            };

            stage = "runtime";
            progress(new Observation("start-runtime"));
            if (request.Mode == "module") modules.Import(request.File);
            else program.Run(new Context { Modules = modules });

            if (request.Async && completion != "Test262:AsyncTestComplete")
                return new Observation("async", Detail: completion ?? "The job queue drained before $DONE signalled completion");
            return new Observation("complete");
        }
        catch (Exception exception)
        {
            return Describe(stage, exception);
        }
        finally
        {
            CallStack.TrimTo(stackDepth);
        }
    }

    private Observation RunStandards(Request request, string source)
    {
        string stage = "parse";
        try
        {
            ScriptRoot? script = null;
            ModuleRoot? module = null;
            if (request.Mode == "module") module = Parser.Parse<ModuleRoot>(source, new ParseOptions(request.File));
            else script = Parser.Parse<ScriptRoot>(source, new ParseOptions(request.File));
            if (request.SyntaxOnly || request.Mode == "harness-parse") return new Observation("complete");
            if (request.HarnessBlocker is not null)
                return new Observation("harness-blocked", Detail: request.HarnessBlocker);

            stage = "harness";
            using IDisposable eval = Interpreter.AllowEval();
            using IDisposable timers = EventLoop.UseTimers();
            using IDisposable loop = EventLoop.Begin(reportUnhandledRejections: false, canBlock: request.CanBlock);
            using TestAgents agents = new();
            EcmaScriptRuntime runtime = new();
            string? completion = null;
            ObjectValue global = runtime.GlobalObject;
            global.DefineOwn(new StringValue("print"), new NativeFunction("print", (_, arguments) =>
            {
                if (arguments.FirstOrDefault() is StringValue value &&
                    (value.Value == "Test262:AsyncTestComplete" || value.Value.StartsWith("Test262:AsyncTestFailure:", StringComparison.Ordinal)))
                    completion = completion is null ? value.Value : "Test262:AsyncTestFailure: duplicate completion";
                return UndefinedValue.Instance;
            }), enumerable: false);
            InstallStandardsHost(runtime, agents);

            foreach (string file in request.Includes)
            {
                progress(new Observation("start-include", Detail: file));
                try
                {
                    if (!standardsHarness.TryGetValue(file, out ScriptRoot? include))
                    {
                        include = Parser.Parse<ScriptRoot>(ReadSource(SuitePath("harness/" + file)), new ParseOptions(file));
                        standardsHarness.Add(file, include);
                    }
                    runtime.Execute(include);
                }
                catch (Exception exception)
                {
                    return Describe(stage, exception, file);
                }
            }

            EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(file =>
            {
                string path = SuitePath(file);
                return File.Exists(path) ? ReadSource(path) : null;
            }, (specifier, referrer) =>
                Path.GetRelativePath(suite, SuitePath(Path.Combine(Path.GetDirectoryName(referrer)!, specifier))).Replace('\\', '/'),
                // These attributes are used by the suite's JavaScript syntax fixtures.
                (name, value) => name == "if" || name.StartsWith("test262", StringComparison.Ordinal) ||
                    name == "type" && value == "json");
            if (module is not null)
            {
                stage = "resolution";
                progress(new Observation("start-runtime"));
                modules.Link(request.File, module);
            }

            stage = "runtime";
            progress(new Observation("start-runtime"));
            if (module is null) runtime.RunScript(script!, modules, request.File);
            else
            {
                PromiseValue evaluation = modules.Evaluate(request.File);
                evaluation.MarkHandled();
                EventLoop.RunPendingJobs();
                if (evaluation.IsPending)
                    EventLoop.Current.RunUntilExternalJobsComplete(() => !evaluation.IsPending);
                if (evaluation.IsRejected) throw new ScriptException(evaluation.Result);
                if (evaluation.IsPending) return new Observation("async", Detail: "Module evaluation is still pending");
            }
            if (request.Async) EventLoop.Current.RunUntilExternalJobsComplete(() => completion is not null);
            else EventLoop.RunPendingJobs();
            agents.CheckFailure();
            return request.Async && completion != "Test262:AsyncTestComplete"
                ? new Observation("async", Detail: completion ?? "The job queue drained before $DONE signalled completion")
                : new Observation("complete");
        }
        catch (Exception exception)
        {
            return Describe(stage, exception);
        }
    }

    private static ObjectValue InstallStandardsHost(EcmaScriptRuntime runtime, TestAgents agents)
    {
        ObjectValue global = runtime.GlobalObject;
        ObjectValue api = new(global.Prototype);
        api.DefineOwn(new StringValue("global"), global);
        api.DefineOwn(new StringValue("gc"), new NativeFunction("gc", (_, _) =>
        {
            GC.Collect();
            return UndefinedValue.Instance;
        }));
        api.DefineOwn(new StringValue("createRealm"), new NativeFunction("createRealm", (_, _) =>
            InstallStandardsHost(new EcmaScriptRuntime(), agents)));
        api.DefineOwn(new StringValue("evalScript"), new NativeFunction("evalScript", (_, arguments) =>
            runtime.EvaluateHostScript(Arguments.Get(arguments, 0))));
        api.DefineOwn(new StringValue("detachArrayBuffer"), new NativeFunction("detachArrayBuffer", (_, arguments) =>
        {
            if (Arguments.Get(arguments, 0) is not ArrayBufferValue buffer)
                throw new ScriptException(new ErrorValue("TypeError", "Expected an ArrayBuffer"));
            buffer.Detach();
            return UndefinedValue.Instance;
        }));
        api.DefineOwn(new StringValue("agent"), agents.CreateHost(global.Prototype));
        global.DefineOwn(new StringValue("$262"), api, enumerable: false);
        return api;
    }

    private Observation? LoadInclude(string file, Context context)
    {
        if (!harness.TryGetValue(file, out var entry))
        {
            try
            {
                entry = (Interpreter.Parse(ReadSource(SuitePath("harness/" + file))), null);
            }
            catch (Exception exception)
            {
                entry = (null, Describe("harness", exception, file + " parse"));
            }
            harness.Add(file, entry);
        }
        if (entry.Failure is not null) return entry.Failure;
        try
        {
            Block program = entry.Program!;
            context.DeclareVars(program.VarNames);
            program.Run(new Context(context) { BlockScope = context });
            foreach (string name in context.Keys)
                Realm.Current.Global.DefineHostBinding(name, context[name]);
            EventLoop.RunPendingJobs();
            return null;
        }
        catch (Exception exception)
        {
            return Describe("harness", exception, file + " evaluation");
        }
    }

    [ThreadStatic] private static bool fullDetail;

    private static Observation Describe(string stage, Exception exception, string? include = null)
    {
        string? error = exception switch
        {
            ParseException or EcmaSyntaxException => "SyntaxError",
            ScriptException { Value: ErrorValue value } => value.Type,
            ScriptException { Value: ObjectValue value } when IsHarnessError(value) => "Test262Error",
            ScriptException => "ThrownValue",
            _ => null,
        };
        string kind = error ?? exception.GetType().Name;
        string detail = kind + ": " + exception.Message;
        if (include is not null) detail = include + " | " + detail;
        // Keep reports bounded when a test throws a large string, unless the request asks for the whole message.
        return new Observation(stage, error, fullDetail ? detail : detail[..Math.Min(500, detail.Length)]);
    }

    private static bool IsHarnessError(ObjectValue value)
    {
        StringValue constructor = new("constructor");
        for (IValue current = value; current is ObjectValue obj; current = obj.Prototype)
            if (obj.GetOwnDescriptor(constructor) is { } descriptor)
                return descriptor.Value is ObjectValue function && function is IFunction &&
                    function.GetOwnDescriptor(new StringValue("name"))?.Value is StringValue { Value: "Test262Error" };
        return false;
    }

    private string SuitePath(string file)
    {
        string path = Path.GetFullPath(file, suite);
        string relative = Path.GetRelativePath(suite, path);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("Test262 path is outside the checkout: " + file);
        return path;
    }

    private static string ReadSource(string path) => Encoding.UTF8.GetString(File.ReadAllBytes(path));
}

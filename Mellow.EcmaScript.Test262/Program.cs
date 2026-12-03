using System.Text;
using System.Text.Json;
using Mellow.Compilers;
using Mellow.EcmaScript;
using Mellow.EcmaScript.Builtins;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Mellow.EcmaScript.Test262 <Test262 checkout>");
    return 2;
}

JsonSerializerOptions json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
void Write(Observation observation) => Console.WriteLine(JsonSerializer.Serialize(observation, json));

TestHost host = new TestHost(Path.GetFullPath(args[0]), Write);
while (Console.ReadLine() is string line)
{
    Request request = JsonSerializer.Deserialize<Request>(line, json)
        ?? throw new InvalidDataException("Missing test request");
    Write(host.Run(request));
}
return 0;

internal sealed record Request(string File, string Source, string Mode, string[] Includes, bool Async,
    string? HarnessBlocker = null, bool SyntaxOnly = false, bool ConstructorSyntax = false);

internal sealed record Observation(string Stage, string? Error = null, string? Detail = null);

internal sealed class TestHost(string suite, Action<Observation> progress)
{
    private readonly Dictionary<string, (Block? Program, Observation? Failure)> harness = new();

    public Observation Run(Request request)
    {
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

    private static Observation Describe(string stage, Exception exception, string? include = null)
    {
        string? error = exception switch
        {
            ParseException or EcmaSyntaxException => "SyntaxError",
            ScriptException { Value: ErrorValue value } => value.Type,
            ScriptException => "ThrownValue",
            _ => null,
        };
        string kind = error ?? exception.GetType().Name;
        string detail = kind + ": " + exception.Message;
        if (include is not null) detail = include + " | " + detail;
        // Keep reports bounded when a test throws a large string.
        return new Observation(stage, error, detail[..Math.Min(500, detail.Length)]);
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

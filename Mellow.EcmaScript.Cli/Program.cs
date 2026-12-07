using System.Text;
using Mellow.Compilers;
using Mellow.EcmaScript;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

const string usage = """
    Runs one or more JavaScript files with Mellow.EcmaScript, in the order given, on one
    shared global environment: what an earlier file declares, a later one can use.

    Usage: Mellow.EcmaScript.Cli [options] <file> [<file> ...]

    Options:
      --module, -m   Run every file as an ECMAScript module, whatever its extension
      --             Treat every argument after this one as a file name
      --help, -h     Show this message

    A file ending in .mjs runs as an ECMAScript module; any other file runs as a script.
    Each file's imports resolve against that file's own directory, and a script can load
    modules dynamically with import(). The host adds one global, console: log, info and
    debug write to standard output, warn and error to standard error. Timers are on, so
    a script that awaits setTimeout waits in real time.
    """;

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine(usage);
    return 0;
}

bool asModules = false;
bool optionsEnded = false;
List<string> files = [];
foreach (string argument in args)
{
    if (!optionsEnded && argument == "--") optionsEnded = true;
    else if (optionsEnded || argument.Length == 0 || argument[0] != '-') files.Add(argument);
    else if (argument is "--module" or "-m") asModules = true;
    else
    {
        Console.Error.WriteLine($"Unknown option: {argument}");
        Console.Error.WriteLine(usage);
        return 2;
    }
}

if (files.Count == 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

// Whatever the host console's code page is, print what the engine prints.
try { Console.OutputEncoding = Encoding.UTF8; }
catch (IOException) { }

EcmaScriptRuntime runtime = new();

// Module ids are absolute file paths. The resolver combines each import's specifier with
// the directory of the file importing it, and an import attribute selects a JSON module.
EcmaScriptRuntime.ModuleGraph modules = runtime.CreateModuleGraph(
    id => File.Exists(id) ? File.ReadAllText(id) : null,
    (specifier, referrer) => Path.GetFullPath(specifier, Path.GetDirectoryName(referrer) ?? "."),
    (attribute, value) => attribute == "type" && value == "json");

InstallConsole();

// Real time, for setTimeout and setInterval: a script that waits for one waits here.
using IDisposable timers = EventLoop.UseTimers();
foreach (string file in files)
{
    string path = Path.GetFullPath(file);
    if (!File.Exists(path))
    {
        Console.Error.WriteLine($"No such file: {file}");
        return 1;
    }

    try
    {
        Run(path);
    }
    catch (Exception exception)
    {
        Report(path, exception);
        return 1;
    }
}

void Run(string path)
{
    if (asModules || Path.GetExtension(path).Equals(".mjs", StringComparison.OrdinalIgnoreCase))
    {
        // ExecuteModule links, evaluates and drains the runtime's queued jobs and timers.
        PromiseValue evaluation = modules.ExecuteModule(path);
        if (evaluation.IsRejected) throw new ScriptException(evaluation.Result);
        if (evaluation.IsPending)
            throw new InvalidOperationException("Module evaluation is still awaiting work the host hasn't delivered");
        return;
    }

    modules.ExecuteScript(File.ReadAllText(path), path);
}

void InstallConsole()
{
    ObjectValue console = new(runtime.GlobalObject.Prototype);
    foreach ((string name, TextWriter writer) in new (string, TextWriter)[]
    {
        ("log", Console.Out), ("info", Console.Out), ("debug", Console.Out),
        ("warn", Console.Error), ("error", Console.Error),
    })
        console.DefineOwn(new StringValue(name), new NativeFunction(name, (_, arguments) =>
        {
            writer.WriteLine(string.Join(" ", arguments.Select(argument => argument.ToString() ?? "")));
            return UndefinedValue.Instance;
        }));
    runtime.GlobalObject.DefineOwn(new StringValue("console"), console, enumerable: false);
}

void Report(string path, Exception exception)
{
    string description = exception switch
    {
        ParseException or EcmaSyntaxException => "SyntaxError: " + exception.Message,
        ScriptException { Value: ErrorValue error } =>
            string.IsNullOrEmpty(error.Message) ? error.Name : $"{error.Name}: {error.Message}",
        ScriptException script => script.Message,
        _ => exception.Message,
    };
    Console.Error.WriteLine($"{path}: {description}");

    // The stack trace's first line repeats the error; the rest are the script's call sites.
    if (exception is ScriptException { ScriptStackTrace: { } trace })
        foreach (string line in trace.Split('\n'))
            if (line.StartsWith("    at ", StringComparison.Ordinal))
                Console.Error.WriteLine(line);
}

return 0;

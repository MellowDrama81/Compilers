namespace Mellow.EcmaScript.Runtime;

/// <summary>The source record used for host resolution and inherited by dynamically compiled code.</summary>
internal sealed class ScriptOrModule(EcmaScriptRuntime.ModuleGraph? modules, string? referrer)
{
    [ThreadStatic]
    private static ScriptOrModule? current;
    private Dictionary<string, List<LoadedModule>>? loadedModules;

    internal EcmaScriptRuntime.ModuleGraph? Modules { get; } = modules;
    internal string? Referrer { get; } = referrer;

    internal static ScriptOrModule? Current => current;

    internal EcmaScriptRuntime.ModuleGraph.SourceModule? FindLoadedModule(string specifier, (string Key, string Value)[] attributes)
    {
        if (loadedModules is null || !loadedModules.TryGetValue(specifier, out List<LoadedModule>? candidates)) return null;
        foreach (LoadedModule candidate in candidates)
            if (attributes.AsSpan().SequenceEqual(candidate.Attributes)) return candidate.Module;
        return null;
    }

    internal void RememberLoadedModule(string specifier, (string Key, string Value)[] attributes,
        EcmaScriptRuntime.ModuleGraph.SourceModule module)
    {
        loadedModules ??= new(StringComparer.Ordinal);
        if (!loadedModules.TryGetValue(specifier, out List<LoadedModule>? candidates))
            loadedModules.Add(specifier, candidates = []);
        candidates.Add(new(attributes, module));
    }

    private sealed record LoadedModule((string Key, string Value)[] Attributes, EcmaScriptRuntime.ModuleGraph.SourceModule Module);

    internal static Scope EnterIfPresent(ScriptOrModule? source) => source is null ? default : Enter(source);

    internal static Scope Enter(ScriptOrModule? source)
    {
        Scope scope = new(current, true);
        current = source;
        return scope;
    }

    internal readonly struct Scope(ScriptOrModule? previous, bool restore) : IDisposable
    {
        public void Dispose()
        {
            if (restore) current = previous;
        }
    }
}

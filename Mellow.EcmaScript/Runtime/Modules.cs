using Mellow.Compilers;
using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    /// <summary>Creates a module graph whose module code shares this runtime's realm.</summary>
    public ModuleGraph CreateModuleGraph(Func<string, string?> source, Func<string, string, string>? resolve = null,
        Func<string, string, bool>? supportsImportAttribute = null) =>
        new(this, source, resolve, supportsImportAttribute);

    private PromiseValue ImportModule(ImportCallSyntax import, Frame frame)
    {
        IValue specifier = Evaluate(import.Specifier, frame);
        IValue options = import.Options is null ? UndefinedValue.Instance : Evaluate(import.Options, frame);
        return ImportModule(specifier, options);
    }

    private PromiseValue ImportModule(IValue specifier, IValue options)
    {
        ScriptOrModule? origin = ScriptOrModule.Current;
        PromiseValue promise = new();
        try
        {
            string name = specifier.AsString();
            (string Key, string Value)[] importAttributes = [];
            if (options is not UndefinedValue)
            {
                if (!PropertyAccess.IsObject(options)) throw EnvironmentRecord.Error("TypeError", "Import options must be an object");
                StringValue withKey = new("with");
                IValue attributes = PropertyAccess.Get(options, withKey, options);
                if (attributes is not UndefinedValue)
                {
                    if (!PropertyAccess.IsObject(attributes)) throw EnvironmentRecord.Error("TypeError", "Import attributes must be an object");
                    var entries = ObjectOperations.EnumerableOwnKeys(attributes, stringsOnly: true)
                        .Select(key => (Key: key.AsString(), Value: PropertyAccess.Get(attributes, key, attributes))).ToArray();
                    if (entries.Any(entry => entry.Value is not (StringValue or CharacterValue)))
                        throw EnvironmentRecord.Error("TypeError", "Import attribute values must be strings");

                    importAttributes = entries.Select(entry => (entry.Key, entry.Value.AsString())).ToArray();
                    string? unsupported = null;
                    foreach ((string key, string value) in importAttributes)
                        if (origin?.Modules?.SupportsImportAttribute(key, value) != true) unsupported ??= key;
                    if (unsupported is not null) throw EnvironmentRecord.Error("TypeError", $"Unsupported import attribute '{unsupported}'");
                }
            }
            if (origin?.Modules is not ModuleGraph modules) throw EnvironmentRecord.Error("TypeError", "The runtime has no module host");
            modules.ImportDynamically(origin, name, importAttributes, promise);
        }
        catch (Exception exception)
        {
            promise.RejectInOwnRealm(ModuleGraph.ModuleFailure(exception));
        }
        return promise;
    }

    /// <summary>Loads and caches modules in a single runtime using a host-supplied resolver.</summary>
    public sealed class ModuleGraph
    {
        private const string defaultBinding = "*default*";
        private readonly EcmaScriptRuntime runtime;
        private readonly Func<string, string?> source;
        private readonly Func<string, string, string>? resolve;
        private readonly Func<string, string, bool>? supportsImportAttribute;
        private readonly Dictionary<(string Name, bool Json), SourceModule> modules = [];

        internal ModuleGraph(EcmaScriptRuntime runtime, Func<string, string?> source, Func<string, string, string>? resolve,
            Func<string, string, bool>? supportsImportAttribute)
        {
            this.runtime = runtime;
            this.source = source;
            this.resolve = resolve;
            this.supportsImportAttribute = supportsImportAttribute;
        }

        /// <summary>Loads and links an entry and its dependencies without evaluating their bodies.</summary>
        public void Link(string specifier, ModuleRoot? root = null)
        {
            using IDisposable scope = runtime.realm.Enter();
            Link(GetOrParse(specifier, root));
        }

        private void Link(SourceModule entry)
        {
            List<SourceModule> graph = [];
            LoadDependencies(entry, [], graph);

            // All export entries must be present before resolving any imports, including imports in cycles.
            var imports = graph.Select(module => (Module: module, Bindings: ResolveImports(module).ToArray())).ToArray();
            foreach (var item in imports)
            {
                foreach ((string name, ExportBinding binding) in item.Bindings)
                    item.Module.Environment.AddImport(name, binding.Read);
                item.Module.Instantiate(runtime);
                item.Module.Linked = true;
            }
        }

        /// <summary>Starts evaluation of a linked module on the active job queue.</summary>
        /// <remarks>Use <see cref="ExecuteModule"/> when the runtime should process its own job queue.</remarks>
        public PromiseValue Evaluate(string specifier)
        {
            using IDisposable scope = runtime.realm.Enter();
            SourceModule entry = GetLinkedModule(specifier);
            AssignCycles(entry);
            return EvaluateCycle(entry);
        }

        /// <summary>Returns the linked module's namespace. Reading an export observes its current binding.</summary>
        public ModuleNamespaceValue GetNamespace(string specifier) => GetLinkedModule(specifier).GetNamespace();

        /// <summary>Links a module, starts evaluation, and drains the runtime's job queue.</summary>
        /// <remarks>The returned promise can remain pending when evaluation awaits work from the host.</remarks>
        public PromiseValue ExecuteModule(string specifier, ModuleRoot? root = null)
        {
            using IDisposable loop = runtime.eventLoop.Enter();
            Link(specifier, root);
            PromiseValue evaluation = Evaluate(specifier);
            runtime.RunPendingJobs();
            return evaluation;
        }

        /// <summary>Parses and runs a Script whose dynamic imports use this graph and its resolver.</summary>
        public IValue ExecuteScript(string source, string? sourceName = null) =>
            ExecuteScript(Parser.Parse<ScriptRoot>(source, new ParseOptions(sourceName)));

        /// <summary>Runs a Script whose dynamic imports use this graph and its resolver.</summary>
        public IValue ExecuteScript(ScriptRoot script, string? referrer = null)
        {
            ArgumentNullException.ThrowIfNull(script);
            return runtime.ExecuteScript(script, this, referrer ?? script.Tree.Span.SourceName);
        }

        internal void ImportDynamically(ScriptOrModule origin, string specifier, (string Key, string Value)[] attributes, PromiseValue promise)
        {
            EventLoop.Current.Enqueue(() =>
            {
                using IDisposable scope = runtime.realm.Enter();
                try
                {
                    SourceModule entry = LoadRequest(origin, specifier, attributes);
                    Link(entry);
                    AssignCycles(entry);
                    EvaluateCycle(entry).Subscribe(_ => promise.ResolveInOwnRealm(entry.GetNamespace()), promise.RejectInOwnRealm);
                }
                catch (Exception exception)
                {
                    promise.RejectInOwnRealm(ModuleFailure(exception));
                }
            });
        }

        internal static IValue ModuleFailure(Exception exception) => exception is ParseException or EcmaSyntaxException
            ? new ErrorValue("SyntaxError", exception.Message) : ScriptException.ToValue(exception);

        internal bool SupportsImportAttribute(string name, string value) =>
            supportsImportAttribute?.Invoke(name, value) == true;

        private SourceModule GetLinkedModule(string specifier) =>
            modules.TryGetValue((specifier, false), out SourceModule? module) && module.Linked ? module :
                throw new InvalidOperationException($"Module '{specifier}' must be linked first.");

        private SourceModule GetOrParse(string name, ModuleRoot? root = null, bool json = false)
        {
            if (modules.TryGetValue((name, json), out SourceModule? module)) return module;
            IValue? jsonValue = null;
            if (root is null)
            {
                string? text = source(name);
                if (modules.TryGetValue((name, json), out module)) return module;
                if (text is null) throw EnvironmentRecord.Error("SyntaxError", $"Cannot find module '{name}'");
                if (json) jsonValue = Builtins.Json.Parse(text);
                else root = Parser.Parse<ModuleRoot>(text, new ParseOptions(name));
            }
            module = new SourceModule(name, root, runtime.global, this, jsonValue);
            modules.Add((name, json), module);
            return module;
        }

        private SourceModule LoadRequest(ScriptOrModule origin, string specifier, (string Key, string Value)[] attributes)
        {
            Array.Sort(attributes, static (left, right) => StringComparer.Ordinal.Compare(left.Key, right.Key));
            if (origin.FindLoadedModule(specifier, attributes) is { } cached) return cached;

            // A host callback can enter this graph again and complete the same request.
            string name = origin.Referrer is string referrer ? resolve?.Invoke(specifier, referrer) ?? specifier : specifier;
            if (origin.FindLoadedModule(specifier, attributes) is { } resolved) return resolved;
            SourceModule module = GetOrParse(name, json: attributes.Contains(("type", "json")));
            if (origin.FindLoadedModule(specifier, attributes) is { } loaded) return loaded;
            origin.RememberLoadedModule(specifier, attributes, module);
            return module;
        }

        private void LoadDependencies(SourceModule module, HashSet<SourceModule> seen, List<SourceModule> graph)
        {
            StackGuard.Check();
            if (module.Linked || !seen.Add(module)) return;
            foreach (ModuleRequestSyntax request in module.Requests)
            {
                foreach (ModuleAttributeSyntax attribute in request.Attributes)
                    if (!SupportsImportAttribute(attribute.Key.Value!, attribute.Value.Value!))
                        throw EnvironmentRecord.Error("TypeError", $"Unsupported import attribute '{attribute.Key.Value}'");
                var attributes = request.Attributes.Select(attribute => (attribute.Key.Value!, attribute.Value.Value!)).ToArray();
                SourceModule dependency = LoadRequest(module.Origin, request.Specifier.Value!, attributes);
                module.Dependencies[request] = dependency;
                LoadDependencies(dependency, seen, graph);
            }
            graph.Add(module);
        }

        private static IEnumerable<(string Name, ExportBinding Binding)> ResolveImports(SourceModule module)
        {
            foreach (ModuleImportSyntax import in module.Imports)
            {
                SourceModule dependency = module.Dependencies[import.Request];
                foreach (ModuleImportBinding binding in import.Bindings)
                    yield return (binding.LocalName.Value!, binding.IsNamespace ? new(dependency, null)
                        : RequireExport(dependency, binding.SourceName?.Value ?? "default"));
            }

            foreach (ExportEntry entry in module.ExplicitExports.Values)
                if (entry.Request is not null && entry.Name is not null)
                    RequireExport(module.Dependencies[entry.Request], entry.Name);
        }

        private static ExportBinding RequireExport(SourceModule module, string name)
        {
            ExportResolution resolution = ResolveExport(module, name, []);
            return resolution.Binding is ExportBinding binding ? binding :
                throw EnvironmentRecord.Error("SyntaxError", resolution.Ambiguous
                    ? $"Export '{name}' of module '{module.Name}' is ambiguous"
                    : $"Module '{module.Name}' does not provide an export named '{name}'");
        }

        private static ExportResolution ResolveExport(SourceModule module, string name, HashSet<(SourceModule, string)> seen)
        {
            StackGuard.Check();
            if (!seen.Add((module, name))) return default;

            if (module.ExplicitExports.TryGetValue(name, out ExportEntry entry))
            {
                if (entry.Request is not null)
                {
                    SourceModule dependency = module.Dependencies[entry.Request];
                    return entry.Name is null ? new(new(dependency, null)) : ResolveExport(dependency, entry.Name, seen);
                }

                if (module.ImportedNames.TryGetValue(entry.Name!, out ExportEntry import))
                {
                    SourceModule dependency = module.Dependencies[import.Request!];
                    return import.Name is null ? new(new(dependency, null))
                        : ResolveExport(dependency, import.Name, seen);
                }
                return new(new(module, entry.Name));
            }

            if (name == "default") return default;
            ExportBinding? found = null;
            foreach (ModuleRequestSyntax request in module.StarExports)
            {
                ExportResolution resolution = ResolveExport(module.Dependencies[request], name, seen);
                if (resolution.Ambiguous) return resolution;
                if (resolution.Binding is not ExportBinding binding) continue;
                if (found is not null && found != binding) return new(null, Ambiguous: true);
                found = binding;
            }
            return new(found);
        }

        private static IEnumerable<string> ExportedNames(SourceModule module, HashSet<SourceModule> seen)
        {
            StackGuard.Check();
            if (!seen.Add(module)) yield break;
            foreach (string name in module.ExplicitExports.Keys) yield return name;
            foreach (ModuleRequestSyntax request in module.StarExports)
                foreach (string name in ExportedNames(module.Dependencies[request], seen))
                    if (name != "default") yield return name;
        }

        private static void AssignCycles(SourceModule entry)
        {
            if (entry.Cycle is not null) return;
            Stack<SourceModule> stack = new();
            Dictionary<SourceModule, int> indexes = [];
            Visit(entry);

            int Visit(SourceModule module)
            {
                StackGuard.Check();
                int index = indexes.Count;
                indexes.Add(module, index);
                int ancestor = index;
                stack.Push(module);
                foreach (SourceModule dependency in module.Dependencies.Values)
                {
                    if (dependency.Cycle is not null) continue;
                    if (!indexes.TryGetValue(dependency, out int target)) target = Visit(dependency);
                    if (dependency.Cycle is null) ancestor = Math.Min(ancestor, target);
                }

                if (ancestor != index) return ancestor;
                ModuleCycle cycle = new();
                SourceModule member;
                do
                {
                    member = stack.Pop();
                    member.Cycle = cycle;
                    cycle.Members.Add(member);
                }
                while (!ReferenceEquals(member, module));
                return index;
            }
        }

        private PromiseValue EvaluateCycle(SourceModule entry)
        {
            ModuleCycle cycle = entry.Cycle!;
            if (cycle.Evaluation is { } cached) return cached;
            PromiseValue evaluation = NewEvaluationPromise();
            cycle.Evaluation = evaluation;
            EvaluateBody(entry, []);

            int remaining = cycle.Members.Count;
            foreach (SourceModule member in cycle.Members)
            {
                if (member.Body is null) continue;
                if (member.Body.IsRejected)
                {
                    evaluation.Reject(member.Body.Result);
                    break;
                }
                if (member.Body.IsFulfilled) CompleteMember();
                else member.Body.Subscribe(_ => CompleteMember(), evaluation.Reject);
            }
            return evaluation;

            void CompleteMember()
            {
                if (--remaining == 0) evaluation.Resolve(UndefinedValue.Instance);
            }
        }

        private static PromiseValue NewEvaluationPromise()
        {
            PromiseValue promise = new();
            promise.MarkHandled();
            return promise;
        }

        private PromiseValue EvaluateBody(SourceModule module, HashSet<SourceModule> active)
        {
            StackGuard.Check();
            if (module.Body is { } cached) return cached;
            PromiseValue evaluation = NewEvaluationPromise();
            module.Body = evaluation;
            active.Add(module);
            int pending = 0;
            foreach (SourceModule dependency in module.Dependencies.Values.Distinct())
            {
                if (active.Contains(dependency)) continue;
                PromiseValue prerequisite = ReferenceEquals(module.Cycle, dependency.Cycle)
                    ? EvaluateBody(dependency, active) : EvaluateCycle(dependency);
                if (prerequisite.IsRejected)
                {
                    evaluation.Reject(prerequisite.Result);
                    break;
                }
                if (!prerequisite.IsPending) continue;
                pending++;
                prerequisite.Subscribe(_ => { if (--pending == 0 && evaluation.IsPending) StartBody(); }, evaluation.Reject);
            }
            active.Remove(module);
            if (pending == 0 && evaluation.IsPending) StartBody();
            return evaluation;

            void StartBody()
            {
                if (module.Cycle!.Evaluation is { IsRejected: true } cycleFailure)
                {
                    evaluation.Reject(cycleFailure.Result);
                    return;
                }
                using IDisposable scope = runtime.realm.Enter();
                Slot<IValue> result = new(UndefinedValue.Instance);
                PromiseValue body = AsyncFunction.Start(module.Execute(runtime), result, runtime.realm, module.Origin);
                if (body.IsFulfilled) evaluation.Resolve(UndefinedValue.Instance);
                else if (body.IsRejected)
                {
                    body.MarkHandled();
                    evaluation.Reject(body.Result);
                }
                else body.Subscribe(_ => evaluation.Resolve(UndefinedValue.Instance), evaluation.Reject);
            }
        }

        internal readonly record struct ExportEntry(ModuleRequestSyntax? Request, string? Name);
        internal sealed class ModuleCycle
        {
            public List<SourceModule> Members { get; } = [];
            public PromiseValue? Evaluation { get; set; }
        }
        private readonly record struct ExportResolution(ExportBinding? Binding, bool Ambiguous = false);
        private readonly record struct ExportBinding(SourceModule Module, string? Name)
        {
            public IValue Read() => Name is null ? Module.GetNamespace() : Module.Environment.Get(Name, strict: true);
        }

        internal sealed class ModuleEnvironment(EnvironmentRecord global) : EnvironmentRecord(global)
        {
            private readonly Dictionary<string, Func<IValue>> imports = new(StringComparer.Ordinal);

            public void AddImport(string name, Func<IValue> read) => imports.Add(name, read);
            public override bool HasBinding(string name) => imports.ContainsKey(name) || base.HasBinding(name);
            public override IValue Get(string name, bool strict = false) =>
                imports.TryGetValue(name, out Func<IValue>? read) ? read() : base.Get(name, strict);
            public override bool Delete(string name) => !imports.ContainsKey(name) && base.Delete(name);
            public override void Set(string name, IValue value, bool strict)
            {
                if (imports.ContainsKey(name)) throw Error("TypeError", $"Cannot assign to import '{name}'");
                base.Set(name, value, strict);
            }
        }

        internal sealed class SourceModule
        {
            private ModuleNamespaceValue? namespaceObject;

            private readonly IValue? jsonValue;

            public SourceModule(string name, ModuleRoot? root, EnvironmentRecord global, ModuleGraph graph, IValue? jsonValue)
            {
                Name = name;
                this.jsonValue = jsonValue;
                Environment = new(global);
                Origin = new(graph, name);
                Frame = new(Environment, Environment, root?.Tree.Text ?? "", true, UndefinedValue.Instance,
                    UndefinedValue.Instance, null, false, Origin: Origin, ImportMeta: new ObjectValue(NullValue.Instance));
                Items = root?.Items.ToArray() ?? [];
                if (jsonValue is not null) ExplicitExports.Add("default", new(null, defaultBinding));
                foreach (IModuleItemSyntax item in Items)
                {
                    if (item is ModuleImportSyntax import)
                    {
                        Imports.Add(import);
                        Requests.Add(import.Request);
                        foreach (ModuleImportBinding binding in import.Bindings)
                            ImportedNames.Add(binding.LocalName.Value!, new(import.Request,
                                binding.IsNamespace ? null : binding.SourceName?.Value ?? "default"));
                    }
                    if (item is ModuleExportSyntax export) AddExport(export);
                }
            }

            public string Name { get; }
            internal ModuleEnvironment Environment { get; }
            private Frame Frame { get; }
            internal ScriptOrModule Origin { get; }
            public IModuleItemSyntax[] Items { get; }
            public List<ModuleRequestSyntax> Requests { get; } = [];
            public List<ModuleImportSyntax> Imports { get; } = [];
            public Dictionary<ModuleRequestSyntax, SourceModule> Dependencies { get; } = [];
            internal Dictionary<string, ExportEntry> ExplicitExports { get; } = new(StringComparer.Ordinal);
            internal Dictionary<string, ExportEntry> ImportedNames { get; } = new(StringComparer.Ordinal);
            public List<ModuleRequestSyntax> StarExports { get; } = [];
            public bool Linked { get; set; }
            public ModuleCycle? Cycle { get; set; }
            public PromiseValue? Body { get; set; }

            private void AddExport(ModuleExportSyntax export)
            {
                if (export.Request is { } request) Requests.Add(request);
                if (export.ExportAll)
                {
                    if (export.ExportedNames.Count == 0) StarExports.Add(export.Request!);
                    else ExplicitExports.Add(export.ExportedNames[0].Value!, new(export.Request, null));
                }
                else if (export.DefaultValue is not null || export.DefaultDeclaration is not null)
                    ExplicitExports.Add("default", new(null, export.DefaultDeclaration?.Name?.Value ?? defaultBinding));
                else if (export.Declaration is not null)
                    foreach (Syntax.Token name in export.ExportedNames) ExplicitExports.Add(name.Value!, new(null, name.Value!));
                else
                    foreach (ExportSpecifierSyntax specifier in export.Specifiers)
                        ExplicitExports.Add(specifier.ExportedName.Value!, new(export.Request, specifier.LocalName.Value!));
            }

            public ModuleNamespaceValue GetNamespace()
            {
                if (namespaceObject is not null) return namespaceObject;
                SortedDictionary<string, Func<IValue>> exports = new(StringComparer.Ordinal);
                foreach (string name in ExportedNames(this, []).Distinct(StringComparer.Ordinal))
                    if (ResolveExport(this, name, []).Binding is ExportBinding binding) exports.Add(name, binding.Read);
                return namespaceObject = new(exports, standards: true);
            }

            internal void Instantiate(EcmaScriptRuntime runtime)
            {
                if (jsonValue is not null)
                {
                    Environment.CreateVar(defaultBinding, UndefinedValue.Instance);
                    return;
                }
                object[] declarations = Items.Where(item => item is not ModuleImportSyntax)
                    .Select(item => item is ModuleExportSyntax { Declaration: { } declaration } ? declaration : item)
                    .Cast<object>().ToArray();
                runtime.InstantiateBody(declarations, Frame);
                foreach (ModuleExportSyntax export in Items.OfType<ModuleExportSyntax>())
                {
                    if (export.DefaultDeclaration is null && export.DefaultValue is null) continue;
                    string name = export.DefaultDeclaration?.Name?.Value ?? defaultBinding;
                    Environment.CreateLexical(name, mutable: export.DefaultDeclaration?.Name is not null);
                    IFunction? function = export.DefaultDeclaration switch
                    {
                        FunctionExpressionSyntax ordinary => runtime.CreateFunction(ordinary.Parameters, ordinary.FunctionBody, Frame,
                            ordinary.Name?.Value ?? "default", sourceText: Frame.Source[ordinary.Start..ordinary.End]),
                        SpecialFunctionSyntax special => runtime.CreateFunction(special.Parameters, special.FunctionBody, Frame,
                            special.Name?.Value ?? "default", sourceText: Frame.Source[special.Start..special.End], flavor: special.Flavor),
                        _ => null,
                    };
                    if (function is not null) Environment.Initialize(name, function);
                }
            }

            internal IEnumerable<Suspension> Execute(EcmaScriptRuntime runtime)
            {
                if (jsonValue is not null)
                {
                    Environment.Initialize(defaultBinding, jsonValue);
                    yield break;
                }
                Slot<Completion> completion = new(default);
                foreach (IModuleItemSyntax item in Items)
                {
                    if (item is ModuleImportSyntax) continue;
                    if (item is ModuleExportSyntax export)
                    {
                        if (export.DefaultValue is { } expression)
                        {
                            Slot<IValue> value = new(UndefinedValue.Instance);
                            foreach (Suspension step in runtime.EvaluateResumable(expression, Frame, value, "default")) yield return step;
                            Environment.Initialize(defaultBinding, value.Value);
                        }
                        else if (export.DefaultDeclaration is ClassExpressionSyntax type)
                        {
                            Slot<IValue> value = new(UndefinedValue.Instance);
                            foreach (Suspension step in runtime.EvaluateResumable(type, Frame, value, "default")) yield return step;
                            Environment.Initialize(type.Name?.Value ?? defaultBinding, value.Value);
                        }
                        else if (export.Declaration is { } declaration)
                            foreach (Suspension step in runtime.ExecuteResumableStatement(declaration, Frame, completion)) yield return step;
                        continue;
                    }
                    foreach (Suspension step in runtime.ExecuteResumableStatement(item, Frame, completion)) yield return step;
                }
            }
        }
    }
}

using Mellow.Compilers;
using Mellow.EcmaScript.Constants;
using Mellow.EcmaScript.Initialisers;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// A statement a block runs before the rest, in order, when the block starts: a function declaration, an
    /// <c>import</c>, or an <c>export</c> of a function.
    /// </summary>
    public interface IHoistedStatement : IBlock
    {
        /// <summary>Whether this statement is hoisted; if so, <see cref="IBlock.Run"/> isn't called.</summary>
        bool IsHoisted { get; }

        void Hoist(Context context);
    }

    /// <summary>
    /// Loads modules for <c>import</c>, given a way to find each module's source by its specifier (the text in quotes,
    /// passed as written). Each module runs once, the first time it's imported, and every importer shares its exports.
    /// Give it to a program's <see cref="Context.Modules"/> before running it.
    /// </summary>
    /// <remarks>
    /// A module is an ordinary program, run in a context of its own, whose <c>export</c>s become its namespace's
    /// properties. Its promise jobs finish before the import does, so a top-level <c>await</c> in it delays its importer,
    /// as in JavaScript. Modules can import each other in a cycle, as long as neither reads the other's bindings before
    /// they've been set.
    /// </remarks>
    public sealed class ModuleLoader
    {
        private readonly Func<string, string?> source;
        private readonly Dictionary<string, ModuleRecord> modules = new Dictionary<string, ModuleRecord>();
        private readonly object gate = new object();

        /// <param name="source">The source of the module with the given specifier, or null if there's none.</param>
        public ModuleLoader(Func<string, string?> source)
        {
            this.source = source;
        }

        /// <summary>Modules given as text, keyed by specifier.</summary>
        public ModuleLoader(IReadOnlyDictionary<string, string> sources)
            : this(specifier => sources.TryGetValue(specifier, out string? text) ? text : null) { }

        /// <summary>Runs the module, if it hasn't run yet, and gives its namespace object.</summary>
        public IValue Import(string specifier) => Load(specifier).Namespace;

        internal Func<string, string?, string>? ResolveSpecifier { get; init; }

        internal ModuleRecord Load(string specifier, string? referrer = null)
        {
            specifier = ResolveSpecifier?.Invoke(specifier, referrer) ?? specifier;
            lock (gate)
            {
                if (modules.TryGetValue(specifier, out ModuleRecord? loaded)) return loaded;

                string text = source(specifier)
                    ?? throw new ScriptException(new ErrorValue("Error", $"Cannot find module '{specifier}'"));
                Block program = Interpreter.Parse(text);

                ModuleRecord record = new ModuleRecord(specifier);
                modules.Add(specifier, record);
                try
                {
                    program.Run(new Context { Modules = this, Module = record });
                }
                catch
                {
                    // A module that failed can be tried again, rather than staying half-run.
                    modules.Remove(specifier);
                    throw;
                }
                record.IsEvaluated = true;
                return record;
            }
        }
    }

    /// <summary>A module that's run, or is running: what it exports, and its namespace object.</summary>
    internal sealed class ModuleRecord
    {
        public ModuleRecord(string specifier)
        {
            Specifier = specifier;
            Namespace = new ModuleNamespaceValue(this);
        }

        public string Specifier { get; }

        /// <summary>Each export, by name, as a way to read its current value (exports are live).</summary>
        public SortedDictionary<string, Func<IValue>> Exports { get; } = new SortedDictionary<string, Func<IValue>>(StringComparer.Ordinal);

        /// <summary>Whether it has finished running. While it hasn't (in a cycle of imports), its exports may be incomplete.</summary>
        public bool IsEvaluated { get; set; }

        public ModuleNamespaceValue Namespace { get; }

        public void Export(string name, Func<IValue> read)
        {
            if (!Exports.TryAdd(name, read))
                throw new ScriptException(new ErrorValue("SyntaxError", $"Duplicate export of '{name}'"));
        }

        /// <summary>The binding an <c>import { name }</c> reads, checking the module provides it.</summary>
        public Func<IValue> Binding(string name)
        {
            if (Exports.TryGetValue(name, out Func<IValue>? read)) return read;
            if (IsEvaluated)
                throw new ScriptException(new ErrorValue("SyntaxError", $"The requested module '{Specifier}' does not provide an export named '{name}'"));
            // Still running, in a cycle: the export may be declared later.
            return () => Exports.TryGetValue(name, out Func<IValue>? later) ? later() : UndefinedValue.Instance;
        }
    }

    /// <summary>
    /// A module's namespace, as <c>import * as ns</c> gives it: a read-only object whose properties are the module's
    /// exports, in alphabetical order, always with their current values.
    /// </summary>
    public sealed class ModuleNamespaceValue : IValue
    {
        private readonly SortedDictionary<string, Func<IValue>> exports;

        internal ModuleNamespaceValue(ModuleRecord module) : this(module.Exports, standards: false) { }

        internal ModuleNamespaceValue(SortedDictionary<string, Func<IValue>> exports, bool standards)
        {
            this.exports = exports;
            IsStandard = standards;
        }

        internal bool IsStandard { get; }
        internal IEnumerable<IValue> Keys => exports.Keys.Select(name => (IValue)new StringValue(name));
        internal bool Has(IValue key) => key is StringValue name && exports.ContainsKey(name.Value) ||
            IsStandard && ReferenceEquals(key, SymbolValue.ToStringTag);

        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties =>
            exports.ToArray().Select(export => new KeyValuePair<IValue, IValue>(new StringValue(export.Key), export.Value()));

        public IValue this[IValue key]
        {
            get => key is StringValue name && exports.TryGetValue(name.Value, out Func<IValue>? read) ? read() :
                IsStandard && ReferenceEquals(key, SymbolValue.ToStringTag) ? new StringValue("Module") : UndefinedValue.Instance;
            set => throw new ScriptException(new ErrorValue("TypeError", $"Cannot assign to read only property '{ValueFormatter.FormatKey(key)}' of a module namespace"));
        }

        internal PropertyDescriptor? GetOwnDescriptor(IValue key) =>
            !Has(key) ? null : key is SymbolValue ? new(false, false, this[key], false) : new(true, false, this[key], true);

        internal bool TryDefine(IValue key, PropertyDescriptor descriptor)
        {
            PropertyDescriptor? current = GetOwnDescriptor(key);
            return current is { } property && !descriptor.IsAccessor &&
                (descriptor.Configurable is null or false) &&
                (descriptor.Enumerable is null || descriptor.Enumerable == property.Enumerable) &&
                (descriptor.Writable is null || descriptor.Writable == property.Writable) &&
                (descriptor.Value is null || Operators.Operations.SameValue(descriptor.Value, property.Value!));
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => ValueFormatter.FormatContainer(this, "[Module] {", "}", "[Module] {...}",
            OwnProperties.Select(property => $"{ValueFormatter.FormatKey(property.Key)}: {ValueFormatter.FormatNested(property.Value)}"));
    }

    /// <summary>
    /// An imported name: reads the exporting module's binding each time, so it sees changes, as JavaScript's live
    /// bindings do. It's read-only. <see cref="Context"/> reads through it.
    /// </summary>
    internal sealed class LiveBinding : IValue
    {
        public LiveBinding(Func<IValue> read)
        {
            Read = read;
        }

        public Func<IValue> Read { get; }

        public IValue this[IValue key] { get => Read()[key]; set => Read()[key] = value; }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);
    }

    internal static class Modules
    {
        /// <summary>The loader for the program <paramref name="context"/> belongs to, or an error if the host gave none.</summary>
        public static ModuleLoader Loader(Context context) => context.Root.Modules
            ?? throw new ScriptException(new ErrorValue("Error", "This program can't import modules: the host hasn't given it a ModuleLoader (Context.Modules)"));

        /// <summary>The module <paramref name="context"/> belongs to, or null for a program the host ran directly.</summary>
        public static ModuleRecord? Current(Context context) => context.Root.Module;

        public static ModuleRecord Load(string specifier, Context context) =>
            Loader(context).Load(specifier, Current(context)?.Specifier);

        public static void CheckTopLevel(Context context, string keyword)
        {
            if (context.FunctionScope is not null)
                throw new ScriptException(new ErrorValue("SyntaxError", $"{keyword} can only be used at the top level of a module"));
        }

        public static string Text(StringConstant specifier) => ((StringValue)specifier.Value).Value;
    }

    #region import

    /// <summary>
    /// <c>import x from "m";</c>, <c>import { a, b as c } from "m";</c>, <c>import * as ns from "m";</c>, combinations
    /// such as <c>import x, { a } from "m";</c>, or just <c>import "m";</c> to run a module. Imports run before the
    /// rest of the program (they're hoisted), and the names they declare are live and read-only.
    /// </summary>
    public class ImportDeclaration : IClosedBlock, IHoistedStatement
    {
        [Nonterminal]
        public ImportDeclaration([Keyword("import")] Token keyword, StringConstant specifier, StatementEnd end)
            : this(null, specifier) { }

        [Nonterminal]
        public ImportDeclaration([Keyword("import")] Token keyword, ImportClause clause, [Keyword("from")] Token from, StringConstant specifier, StatementEnd end)
            : this(clause, specifier) { }

        private ImportDeclaration(ImportClause? clause, StringConstant specifier)
        {
            Clause = clause;
            Specifier = Modules.Text(specifier);
        }

        public ImportClause? Clause { get; }
        public string Specifier { get; }

        public bool IsHoisted => true;

        public void Hoist(Context context)
        {
            Modules.CheckTopLevel(context, "import");
            ModuleRecord module = Modules.Load(Specifier, context);
            Clause?.Bind(context, module);
        }

        public void Run(Context context) => Hoist(context);
    }

    /// <summary>What an <c>import</c> declares: a default import, a namespace, named imports, or a default with one of the others.</summary>
    public abstract class ImportClause : ISourceNode
    {
        internal abstract void Bind(Context context, ModuleRecord module);

        protected static void Declare(Context context, string name, Func<IValue> read)
        {
            context.Add(name, new LiveBinding(read));
            context.MakeConstant(name);
        }
    }

    /// <summary><c>import x from "m"</c>: the module's default export.</summary>
    public class DefaultImport : ImportClause
    {
        [Nonterminal]
        public DefaultImport(Token<Patterns.Identifier> name)
        {
            Name = name.Value;
        }

        [Nonterminal]
        public DefaultImport(Token<Patterns.Identifier> name, [Literal(",")] Token comma, NamespaceImport rest)
        {
            Name = name.Value;
            Rest = rest;
        }

        [Nonterminal]
        public DefaultImport(Token<Patterns.Identifier> name, [Literal(",")] Token comma, NamedImports rest)
        {
            Name = name.Value;
            Rest = rest;
        }

        public string Name { get; }

        /// <summary>A namespace or named imports after the default, or null.</summary>
        public ImportClause? Rest { get; }

        internal override void Bind(Context context, ModuleRecord module)
        {
            Declare(context, Name, module.Binding("default"));
            Rest?.Bind(context, module);
        }
    }

    /// <summary><c>import * as ns from "m"</c>: the module's namespace object.</summary>
    public class NamespaceImport : ImportClause
    {
        [Nonterminal]
        public NamespaceImport([Literal("*")] Token star, [Keyword("as")] Token keyword, Token<Patterns.Identifier> name)
        {
            Name = name.Value;
        }

        public string Name { get; }

        internal override void Bind(Context context, ModuleRecord module)
        {
            context.Add(Name, module.Namespace);
            context.MakeConstant(Name);
        }
    }

    /// <summary><c>import { a, b as c } from "m"</c>: exports by name, optionally renamed.</summary>
    public class NamedImports : ImportClause
    {
        [Nonterminal]
        public NamedImports([Literal("{")] Token left, [Separator(",")] IEnumerable<ImportSpecifier> specifiers, [Literal("}")] Token right)
        {
            Specifiers = specifiers.ToArray();
        }

        [Nonterminal]
        public NamedImports([Literal("{")] Token left, [Separator(",")] IEnumerable<ImportSpecifier> specifiers, [Literal(",")] Token comma, [Literal("}")] Token right)
        {
            Specifiers = specifiers.ToArray();
        }

        [Nonterminal]
        public NamedImports([Literal("{")] Token left, [Literal("}")] Token right)
        {
            Specifiers = Array.Empty<ImportSpecifier>();
        }

        public IReadOnlyList<ImportSpecifier> Specifiers { get; }

        internal override void Bind(Context context, ModuleRecord module)
        {
            foreach (ImportSpecifier specifier in Specifiers)
                Declare(context, specifier.Local, module.Binding(specifier.Imported));
        }
    }

    /// <summary><c>a</c> or <c>a as b</c> in named imports. The name imported can be any word, such as <c>default</c>.</summary>
    public class ImportSpecifier : ISourceNode
    {
        [Nonterminal]
        public ImportSpecifier(Token<Patterns.Identifier> name)
        {
            Imported = Local = name.Value;
        }

        [Nonterminal]
        public ImportSpecifier(Token<Patterns.IdentifierName> imported, [Keyword("as")] Token keyword, Token<Patterns.Identifier> local)
        {
            Imported = imported.Value;
            Local = local.Value;
        }

        public string Imported { get; }
        public string Local { get; }
    }

    #endregion

    #region export

    /// <summary>
    /// <c>export</c> before a declaration: <c>export const a = 1;</c>, <c>export function f() {}</c>,
    /// <c>export class C {}</c>. Declares the names as usual, and exports them under the same names. An exported
    /// function is hoisted like any function declaration.
    /// </summary>
    public class ExportDeclaration : IClosedBlock, IHoistedStatement
    {
        [Nonterminal]
        public ExportDeclaration([Keyword("export")] Token keyword, VariableDeclaration declaration, StatementEnd end)
        {
            Declaration = declaration;
        }

        [Nonterminal]
        public ExportDeclaration([Keyword("export")] Token keyword, FunctionDeclaration declaration)
        {
            Declaration = declaration;
        }

        [Nonterminal]
        public ExportDeclaration([Keyword("export")] Token keyword, ClassDeclaration declaration)
        {
            Declaration = declaration;
        }

        /// <summary>A <see cref="VariableDeclaration"/>, <see cref="FunctionDeclaration"/> or <see cref="ClassDeclaration"/>.</summary>
        public ISourceNode Declaration { get; }

        /// <summary>The names declared and exported.</summary>
        public IEnumerable<string> Names => Declaration switch
        {
            VariableDeclaration variables => variables.Names,
            FunctionDeclaration function => new[] { function.Name.Value },
            ClassDeclaration type => new[] { type.Name },
            _ => Enumerable.Empty<string>(),
        };

        public bool IsHoisted => Declaration is FunctionDeclaration;

        public void Hoist(Context context)
        {
            ((FunctionDeclaration)Declaration).Run(context);
            Register(context);
        }

        public void Run(Context context)
        {
            switch (Declaration)
            {
                case VariableDeclaration variables: variables.Execute(context); break;
                case IBlock statement: statement.Run(context); break;
            }
            Register(context);
        }

        /// <summary>Exports the declared names, read from <paramref name="scope"/> each time, so they're live.</summary>
        internal void Register(Context scope)
        {
            Modules.CheckTopLevel(scope, "export");
            if (Modules.Current(scope) is not ModuleRecord module) return;
            foreach (string name in Names)
                module.Export(name, () => scope[name]);
        }
    }

    /// <summary>
    /// <c>export default value;</c>, <c>export default function f() {}</c> or <c>export default class C {}</c>: the
    /// module's default export. An anonymous function or class is named <c>default</c>.
    /// </summary>
    public class ExportDefault : IClosedBlock, IHoistedStatement
    {
        [Nonterminal]
        public ExportDefault([Keyword("export")] Token keyword, [Keyword("default")] Token defaultKeyword, IResolvable value, StatementEnd end)
        {
            Value = value;
        }

        [Nonterminal]
        public ExportDefault([Keyword("export")] Token keyword, [Keyword("default")] Token defaultKeyword, FunctionDeclaration declaration)
        {
            Declaration = declaration;
        }

        [Nonterminal]
        public ExportDefault([Keyword("export")] Token keyword, [Keyword("default")] Token defaultKeyword, ClassDeclaration declaration)
        {
            Declaration = declaration;
        }

        /// <summary><c>export default function() {}</c> and <c>export default class {}</c> need no <c>;</c>, as in JavaScript.</summary>
        [Nonterminal]
        public ExportDefault([Keyword("export")] Token keyword, [Keyword("default")] Token defaultKeyword, INamedDefinition value)
        {
            Value = value;
        }

        /// <summary>The value exported, or null for a declaration.</summary>
        public IResolvable? Value { get; }

        /// <summary>The function or class declared and exported, or null.</summary>
        public IBlock? Declaration { get; }

        public bool IsHoisted => Declaration is FunctionDeclaration;

        public void Hoist(Context context)
        {
            Declaration!.Run(context);
            Register(context, () => context[((FunctionDeclaration)Declaration).Name.Value]);
        }

        public void Run(Context context)
        {
            switch (Declaration)
            {
                case ClassDeclaration type:
                    type.Run(context);
                    Register(context, () => context[type.Name]);
                    break;
                default:
                    IValue value = Value is INamedDefinition definition ? definition.Resolve(context, "default") : Value!.Resolve(context);
                    Register(context, () => value);
                    break;
            }
        }

        internal static void Register(Context scope, Func<IValue> read)
        {
            Modules.CheckTopLevel(scope, "export");
            Modules.Current(scope)?.Export("default", read);
        }
    }

    /// <summary>
    /// <c>export { a, b as c };</c>, or <c>export { a, b as c } from "m";</c> to export another module's bindings.
    /// </summary>
    public class ExportList : IClosedBlock
    {
        [Nonterminal]
        public ExportList([Keyword("export")] Token keyword, ExportSpecifiers specifiers, StatementEnd end)
        {
            Specifiers = specifiers.Items;
        }

        [Nonterminal]
        public ExportList([Keyword("export")] Token keyword, ExportSpecifiers specifiers, [Keyword("from")] Token from, StringConstant specifier, StatementEnd end)
        {
            Specifiers = specifiers.Items;
            From = Modules.Text(specifier);
        }

        public IReadOnlyList<ExportSpecifier> Specifiers { get; }

        /// <summary>The module re-exported from, or null for this module's own bindings.</summary>
        public string? From { get; }

        public void Run(Context context)
        {
            Modules.CheckTopLevel(context, "export");
            ModuleRecord? source = From is null ? null : Modules.Load(From, context);
            if (Modules.Current(context) is not ModuleRecord module) return;
            foreach (ExportSpecifier specifier in Specifiers)
            {
                string local = specifier.Local;
                module.Export(specifier.Exported, source is null ? () => context[local] : source.Binding(local));
            }
        }
    }

    /// <summary>The braces of an <see cref="ExportList"/>: <c>{ a, b as c }</c>, possibly empty, with an optional trailing comma.</summary>
    public class ExportSpecifiers : ISourceNode
    {
        [Nonterminal]
        public ExportSpecifiers([Literal("{")] Token left, [Separator(",")] IEnumerable<ExportSpecifier> items, [Literal("}")] Token right)
        {
            Items = items.ToArray();
        }

        [Nonterminal]
        public ExportSpecifiers([Literal("{")] Token left, [Separator(",")] IEnumerable<ExportSpecifier> items, [Literal(",")] Token comma, [Literal("}")] Token right)
        {
            Items = items.ToArray();
        }

        [Nonterminal]
        public ExportSpecifiers([Literal("{")] Token left, [Literal("}")] Token right)
        {
            Items = Array.Empty<ExportSpecifier>();
        }

        public IReadOnlyList<ExportSpecifier> Items { get; }
    }

    /// <summary><c>a</c> or <c>a as b</c> in an export list. The exported name can be any word, such as <c>default</c>.</summary>
    public class ExportSpecifier : ISourceNode
    {
        [Nonterminal]
        public ExportSpecifier(Token<Patterns.IdentifierName> name)
        {
            Local = Exported = name.Value;
        }

        [Nonterminal]
        public ExportSpecifier(Token<Patterns.IdentifierName> local, [Keyword("as")] Token keyword, Token<Patterns.IdentifierName> exported)
        {
            Local = local.Value;
            Exported = exported.Value;
        }

        public string Local { get; }
        public string Exported { get; }
    }

    /// <summary>
    /// <c>export * from "m";</c> re-exports every export of another module but its default, and
    /// <c>export * as ns from "m";</c> exports its namespace under one name.
    /// </summary>
    public class ExportAll : IClosedBlock
    {
        [Nonterminal]
        public ExportAll([Keyword("export")] Token keyword, [Literal("*")] Token star, [Keyword("from")] Token from, StringConstant specifier, StatementEnd end)
        {
            From = Modules.Text(specifier);
        }

        [Nonterminal]
        public ExportAll([Keyword("export")] Token keyword, [Literal("*")] Token star, [Keyword("as")] Token asKeyword, Token<Patterns.IdentifierName> name, [Keyword("from")] Token from, StringConstant specifier, StatementEnd end)
        {
            From = Modules.Text(specifier);
            Name = name.Value;
        }

        public string From { get; }

        /// <summary>The name the namespace is exported under, or null to re-export each binding.</summary>
        public string? Name { get; }

        public void Run(Context context)
        {
            Modules.CheckTopLevel(context, "export");
            ModuleRecord source = Modules.Load(From, context);
            if (Modules.Current(context) is not ModuleRecord module) return;
            if (Name is not null)
            {
                module.Export(Name, () => source.Namespace);
                return;
            }
            foreach (KeyValuePair<string, Func<IValue>> export in source.Exports.ToArray())
                if (export.Key != "default" && !module.Exports.ContainsKey(export.Key)) module.Export(export.Key, export.Value);
        }
    }

    #endregion
}

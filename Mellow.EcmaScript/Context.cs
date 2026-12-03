using Mellow.EcmaScript.Values;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mellow.EcmaScript
{
    public class Context
    {
        private readonly Dictionary<string, IValue> variables = new Dictionary<string, IValue>();

        public Context(Context? parent = null, IValue? thisValue = null)
        {
            Parent = parent;
            ThisValue = thisValue ?? UndefinedValue.Instance;
        }

        public Context? Parent { get; }

        /// <summary>Allows the Test262 host to run separate harness files in one prepared scope.</summary>
        internal Context? BlockScope { get; init; }

        /// <summary>The outermost scope: the one the host passed in, where the program's settings live.</summary>
        internal Context Root
        {
            get
            {
                Context scope = this;
                while (scope.Parent is not null) scope = scope.Parent;
                return scope;
            }
        }

        /// <summary>
        /// What <c>import</c> loads modules with. Set it on the context a program is run with; scopes inside it use the
        /// same one. Without it, <c>import</c> is an error.
        /// </summary>
        public ModuleLoader? Modules { get; set; }

        /// <summary>For a module's top-level context, the module, which its <c>export</c>s add to.</summary>
        internal ModuleRecord? Module { get; set; }

        /// <summary>
        /// The <c>this</c> of a function's scope, or <c>undefined</c> for a scope that takes it from its parent. In a
        /// derived class's constructor it's set by <c>super(...)</c>.
        /// </summary>
        public IValue ThisValue { get; internal set; }

        /// <summary>The function whose body this scope is (not an arrow function's), so <c>super</c> can find its home object.</summary>
        internal FunctionValue? Function { get; set; }

        /// <summary>In a scope made by <c>new</c>, the function it was applied to, which <c>super(...)</c> passes on.</summary>
        internal IFunction? NewTarget { get; set; }

        /// <summary>The nearest enclosing scope that belongs to a function other than an arrow function, or <c>null</c>.</summary>
        internal Context? FunctionScope
        {
            get
            {
                for (Context? scope = this; scope is not null; scope = scope.Parent)
                    if (scope.Function is not null) return scope;
                return null;
            }
        }

        public IValue this[string key] 
        { 
            get
            {
                // A function's own scope always answers this, even when it's undefined (an unbound call), so it doesn't
                // see the this of the code around it. Other scopes (blocks, arrow functions) take it from their parent.
                if (key == "this" && (ThisValue is not UndefinedValue || Function is not null))
                    return ThisValue is UninitialisedThis ? throw UninitialisedThis.Error() : ThisValue;

                if (variables.TryGetValue(key, out IValue? value))
                {
                    if (uninitialised is not null && uninitialised.Contains(key)) throw NotInitialised(key);
                    // An imported name reads the exporting module's binding, so it's live.
                    return value is LiveBinding live ? live.Read() : value;
                }

                
                // Built-ins (Math, Object, parseInt...) are found last, so a script's own variables shadow them.
                if (Parent is null) return key == "globalThis" ? Realm.Current.Global : ReadGlobal(key);

                return Parent[key];
            } 

            set
            {
                if (variables.ContainsKey(key))
                {
                    if (uninitialised is not null && uninitialised.Contains(key)) throw NotInitialised(key);
                    if (constants is not null && constants.Contains(key))
                        throw new ScriptException(new ErrorValue("TypeError", $"Assignment to constant variable '{key}'"));
                    variables[key] = value;
                }
                else if (Parent is null)
                {
                    // A global a script added to globalThis can be assigned by name.
                    if (Realm.Current.Global.HasAdded(key))
                    {
                        Realm.Current.Global[new StringValue(key)] = value;
                        return;
                    }
                    if (Builtins.Globals.Get(key) is not UndefinedValue)
                        throw new Exception($"{key} is built in and can't be assigned; declare it with var to shadow it");
                    throw NotDefined(key);
                }
                else
                {
                    Parent[key] = value;
                }
            }
        }

        public ICollection<string> Keys => variables.Keys;

        /// <summary>Names declared by <c>let</c> or <c>const</c> whose declaration hasn't run yet (see <see cref="Hoist"/>).</summary>
        private HashSet<string>? uninitialised;

        /// <summary>Names declared by <c>const</c>, which can't be assigned.</summary>
        private HashSet<string>? constants;

        /// <summary>
        /// Declares a name, or initialises one that <see cref="Hoist"/> declared. A name already declared and initialised
        /// in this scope is an error.
        /// </summary>
        public void Add(string key, IValue value)
        {
            if (AssignsDeclarations)
            {
                Parent![key] = value;
                return;
            }
            if (variables.ContainsKey(key))
            {
                if (uninitialised is null || !uninitialised.Remove(key)) throw new Exception($"{key} already declared");
                variables[key] = value;
                return;
            }
            variables.Add(key, value);
        }

        /// <summary>
        /// Declares a <c>let</c> or <c>const</c> name at the start of its block, before its declaration runs: the temporal
        /// dead zone. Until <see cref="Add"/> initialises it, using it is a <c>ReferenceError</c>, so it hides any outer
        /// name of the same name for the whole block, as in JavaScript.
        /// </summary>
        public void Hoist(string key)
        {
            if (variables.ContainsKey(key)) throw new Exception($"{key} already declared");
            variables.Add(key, UndefinedValue.Instance);
            (uninitialised ??= new HashSet<string>()).Add(key);
        }

        /// <summary>
        /// Set on a scope that a <c>var</c> pattern is bound in: its names are assigned in the scopes around it, where
        /// the function declared them, rather than declared here.
        /// </summary>
        internal bool AssignsDeclarations { get; init; }

        /// <summary>
        /// Declares a <c>var</c> name as <c>undefined</c>, as a function or program does for each one in its body when
        /// it starts. A name already declared, such as a parameter, keeps its value.
        /// </summary>
        internal void DeclareVar(string key) => variables.TryAdd(key, UndefinedValue.Instance);

        /// <summary>Declares every name in <paramref name="names"/> (see <see cref="DeclareVar"/>).</summary>
        internal void DeclareVars(string[] names)
        {
            foreach (string name in names) DeclareVar(name);
        }

        /// <summary>Makes a name declared in this scope read-only, as <c>const</c> does.</summary>
        public void MakeConstant(string key) => (constants ??= new HashSet<string>()).Add(key);

        /// <summary>
        /// A new scope beside this one (with the same parent) holding copies of <paramref name="names"/>: the fresh
        /// bindings a <c>for (let ...)</c> loop gives each iteration, so closures made in different iterations don't
        /// share a variable.
        /// </summary>
        public Context CopyForIteration(IReadOnlyCollection<string> names)
        {
            Context copy = new Context(Parent, ThisValue);
            foreach (string name in names)
            {
                copy.variables.Add(name, variables[name]);
                if (uninitialised is not null && uninitialised.Contains(name)) (copy.uninitialised ??= new HashSet<string>()).Add(name);
                if (constants is not null && constants.Contains(name)) copy.MakeConstant(name);
            }
            return copy;
        }

        /// <summary>A global by name. One that doesn't exist is a <c>ReferenceError</c>, as in JavaScript.</summary>
        private static IValue ReadGlobal(string key)
        {
            IValue value = Realm.Current.Global.Get(key);
            // Outside any function, this is undefined, as in a module.
            if (value is UndefinedValue && key != "this" && !Realm.Current.Global.Has(key)) throw NotDefined(key);
            return value;
        }

        private static UndeclaredException NotDefined(string key) => new UndeclaredException(key);

        private static ScriptException NotInitialised(string key) =>
            new ScriptException(new ErrorValue("ReferenceError", $"Cannot access '{key}' before initialization"));
                
        public bool Remove(string key) => variables.Remove(key);

        public IValue? Return { get; set; }

        /// <summary>Set by <c>break</c> or <c>continue</c>. Blocks pass it outwards until a loop (or label) consumes it.</summary>
        public Jump Jump { get; private set; }

        /// <summary>The label of a pending <c>break label</c> or <c>continue label</c>; null for an unlabelled jump.</summary>
        public string? JumpLabel { get; private set; }

        /// <summary>True when the rest of the current block should be skipped: after a <c>return</c>, <c>break</c> or <c>continue</c>.</summary>
        public bool Interrupted => Return is not null || Jump != Jump.None;

        public void SetJump(Jump jump, string? label = null)
        {
            Jump = jump;
            JumpLabel = jump == Jump.None ? null : label;
        }

        public void ClearJump() => SetJump(Jump.None);

        /// <summary>Copies a pending <c>return</c>, <c>break</c> or <c>continue</c> from an inner scope to this one.</summary>
        public void TakeInterruption(Context inner)
        {
            if (inner.Return is not null) Return = inner.Return;
            if (inner.Jump != Jump.None) SetJump(inner.Jump, inner.JumpLabel);
        }

        /// <summary>The error for a pending jump that nothing consumed, e.g. <c>'break' outside a loop</c>.</summary>
        public string UnhandledJumpMessage()
        {
            string keyword = Jump.ToString().ToLowerInvariant();
            return JumpLabel is null
                ? $"'{keyword}' outside a loop"
                : $"'{keyword} {JumpLabel}' doesn't match an enclosing label";
        }
    }
}

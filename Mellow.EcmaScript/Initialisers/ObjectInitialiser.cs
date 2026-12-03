using Mellow.Compilers;
using Mellow.EcmaScript.Constants;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Initialisers
{
    /// <summary>
    /// An object literal: <c>{ name: "Ann", "full name": x, 1: true, [key]: v, age, greet() {}, get size() {}, ...other }</c>,
    /// <c>{}</c>. A trailing comma is allowed. Evaluates to a new <see cref="ObjectValue"/>.
    /// </summary>
    /// <remarks>
    /// As in JavaScript, a statement that starts with <c>{</c> is a block, so <c>{};</c> is an empty block followed by an
    /// empty statement. Both readings do nothing, so it doesn't matter which one the parser picks.
    /// </remarks>
    public class ObjectInitialiser : IFactor
    {
        [Nonterminal]
        public ObjectInitialiser([Literal("{")] Token leftBrace, [Separator(",")] IEnumerable<PropertyDefinition> properties, [Literal("}")] Token rightBrace)
        {
            Properties = properties.ToArray();
        }

        [Nonterminal]
        public ObjectInitialiser([Literal("{")] Token leftBrace, [Separator(",")] IEnumerable<PropertyDefinition> properties, [Literal(",")] Token trailingComma, [Literal("}")] Token rightBrace)
        {
            Properties = properties.ToArray();
        }

        [Nonterminal]
        public ObjectInitialiser([Literal("{")] Token leftBrace, [Literal("}")] Token rightBrace)
        {
            Properties = Array.Empty<PropertyDefinition>();
        }

        public IReadOnlyList<PropertyDefinition> Properties { get; }

        public IValue Resolve(Context context)
        {
            ObjectValue result = Realm.NewObject();
            foreach (PropertyDefinition property in Properties)
            {
                if (property is DataProperty { Name.IsPrivate: true } or MethodLikeDefinition { Name.IsPrivate: true })
                    throw new ScriptException(new ErrorValue("SyntaxError", "Private names can only be used in a class"));
                property.Apply(context, result);
            }
            return result;
        }

        public override string ToString() => $"{{{string.Join(", ", Properties)}}}";
    }

    /// <summary>
    /// A property's name where it's defined, in an object literal or a class: a name (keywords allowed), a string, an
    /// integer, or a computed key in brackets, <c>[expression]</c>, evaluated when the object or class is created.
    /// </summary>
    public class PropertyName : ISourceNode
    {
        [Nonterminal]
        public PropertyName(Token<Patterns.IdentifierName> name)
        {
            Key = new StringValue(name.Value);
        }

        [Nonterminal]
        public PropertyName(StringConstant name)
        {
            Key = name.Value;
        }

        [Nonterminal]
        public PropertyName(IntegerConstant name)
        {
            Key = name.Value;
        }

        [Nonterminal]
        public PropertyName([Literal("[")] Token leftBracket, IResolvable key, [Literal("]")] Token rightBracket)
        {
            Computed = key;
        }

        /// <summary><c>#x</c>: a private name, which only a class's members can have.</summary>
        [Nonterminal]
        public PropertyName(Token<Patterns.PrivateIdentifier> name)
        {
            Private = name.Value;
        }

        /// <summary>For a private name, its spelling, with the <c>#</c>; otherwise <c>null</c>.</summary>
        public string? Private { get; }

        public bool IsPrivate => Private is not null;

        /// <summary>The key, or <c>null</c> if it's computed.</summary>
        public IValue? Key { get; }

        /// <summary>The expression in brackets for a computed key, or <c>null</c>.</summary>
        public IResolvable? Computed { get; }

        public IValue Resolve(Context context) =>
            Key ?? (Private is not null ? PrivateName.Find(context, Private) : Computed!.Resolve(context));

        /// <summary>Whether this is the plain name <paramref name="name"/>, not computed: as <c>constructor</c> must be.</summary>
        public bool Is(string name) => Key is StringValue text && text.Value == name;

        /// <summary>The name a function defined with this key gets.</summary>
        internal static string FunctionName(IValue key) => key switch
        {
            StringValue text => text.Value,
            // As in JavaScript: [Symbol.iterator]() { ... } is named "[Symbol.iterator]".
            SymbolValue symbol => $"[{symbol.Description}]",
            PrivateName name => name.Description,
            _ => key.AsString(),
        };

        public override string ToString() => Private ?? (Computed is null ? ValueFormatter.FormatKey(Key!) : $"[{Computed}]");
    }

    /// <summary>One entry in an object literal. See the subclasses for each kind.</summary>
    public abstract class PropertyDefinition : ISourceNode
    {
        /// <summary>Adds the property to the object being built.</summary>
        internal abstract void Apply(Context context, ObjectValue target);
    }

    /// <summary><c>key: value</c>. A later property replaces an earlier one with the same key.</summary>
    public class DataProperty : PropertyDefinition
    {
        [Nonterminal]
        public DataProperty(PropertyName name, [Literal(":")] Token colon, IResolvable value)
        {
            Name = name;
            Value = value;
        }

        public PropertyName Name { get; }
        public IResolvable Value { get; }

        internal override void Apply(Context context, ObjectValue target)
        {
            IValue key = Name.Resolve(context);
            // An anonymous function takes the property's name: {f: () => 1}.f.name is "f".
            IValue value = Value is INamedDefinition definition
                ? definition.Resolve(context, PropertyName.FunctionName(key))
                : Value.Resolve(context);
            target.DefineOwn(key, value);
        }

        public override string ToString() => $"{Name}: {Value}";
    }

    /// <summary><c>{ name }</c>: short for <c>{ name: name }</c>.</summary>
    public class ShorthandProperty : PropertyDefinition
    {
        [Nonterminal]
        public ShorthandProperty(Variable variable)
        {
            Variable = variable;
        }

        public Variable Variable { get; }

        internal override void Apply(Context context, ObjectValue target) =>
            target.DefineOwn(new StringValue(Variable.Key), Variable.Resolve(context));

        public override string ToString() => Variable.Key;
    }

    /// <summary>
    /// <c>...source</c>: copies <c>source</c>'s own enumerable properties (reading any getters). Later properties replace
    /// earlier ones with the same key, so <c>{...defaults, ...options}</c> lets <c>options</c> win.
    /// </summary>
    public class SpreadProperty : PropertyDefinition
    {
        [Nonterminal]
        public SpreadProperty([Literal("...")] Token dots, IResolvable value)
        {
            Value = value;
        }

        public IResolvable Value { get; }

        internal override void Apply(Context context, ObjectValue target)
        {
            foreach (KeyValuePair<IValue, IValue> copied in Spread.Properties(Value.Resolve(context)))
                target.DefineOwn(copied.Key, copied.Value);
        }

        public override string ToString() => $"...{Value}";
    }

    /// <summary>
    /// A method, getter or setter: something an object literal and a class body can both define. In an object literal
    /// it's enumerable, like any property; in a class it isn't, so instances don't list their class's methods.
    /// </summary>
    public abstract class MethodLikeDefinition : PropertyDefinition, IClassElement
    {
        protected MethodLikeDefinition(PropertyName name, Parameters parameters, Block body)
        {
            Name = name;
            Parameters = parameters;
            Body = body;
        }

        public PropertyName Name { get; }
        public Parameters Parameters { get; }
        public Block Body { get; }

        internal override void Apply(Context context, ObjectValue target) => Define(context, target, enumerable: true);

        /// <summary>
        /// Defines the method on <paramref name="target"/>, which is also its home object: <c>super.name</c> in it reads
        /// from <paramref name="target"/>'s prototype.
        /// </summary>
        internal abstract void Define(Context scope, IPropertyHolder target, bool enumerable);

        protected FunctionValue CreateFunction(Context scope, IPropertyHolder home, string name, FunctionMode mode = FunctionMode.Normal) =>
            new FunctionValue(scope, Parameters, Body, FunctionKind.Method, name, home, mode);
    }

    /// <summary><c>name(a, b) { ... }</c>: short for <c>name: function(a, b) { ... }</c>, but it can use <c>super</c>, and can't be called with <c>new</c>.</summary>
    public class MethodDefinition : MethodLikeDefinition
    {
        [Nonterminal]
        public MethodDefinition(PropertyName name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(name, parameters, body) { }

        [Nonterminal]
        public MethodDefinition(PropertyName name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(name, Parameters.None, body) { }

        internal override void Define(Context scope, IPropertyHolder target, bool enumerable)
        {
            IValue key = Name.Resolve(scope);
            target.DefineOwn(key, CreateFunction(scope, target, PropertyName.FunctionName(key)), enumerable);
        }

        public override string ToString() => $"{Name}({Parameters}) {{ ... }}";
    }

    /// <summary>
    /// <c>*name(a, b) { ... }</c> or <c>async name(a, b) { ... }</c>: a generator or async method, in an object literal
    /// or a class. A class's <c>constructor</c> can't be either.
    /// </summary>
    public abstract class PausingMethodDefinition : MethodLikeDefinition
    {
        protected PausingMethodDefinition(PropertyName name, Parameters parameters, Block body, FunctionMode mode) : base(name, parameters, body)
        {
            Mode = mode;
        }

        public FunctionMode Mode { get; }

        internal override void Define(Context scope, IPropertyHolder target, bool enumerable)
        {
            IValue key = Name.Resolve(scope);
            target.DefineOwn(key, CreateFunction(scope, target, PropertyName.FunctionName(key), Mode), enumerable);
        }

        public override string ToString() => $"{Mode switch { FunctionMode.Async => "async ", FunctionMode.AsyncGenerator => "async *", _ => "*" }}{Name}({Parameters}) {{ ... }}";
    }

    /// <summary><c>*name(a, b) { ... }</c>: a generator method.</summary>
    public class GeneratorMethodDefinition : PausingMethodDefinition
    {
        [Nonterminal]
        public GeneratorMethodDefinition([Literal("*")] Token star, PropertyName name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(name, parameters, body, FunctionMode.Generator) { }

        [Nonterminal]
        public GeneratorMethodDefinition([Literal("*")] Token star, PropertyName name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(name, Parameters.None, body, FunctionMode.Generator) { }
    }

    /// <summary><c>async name(a, b) { ... }</c>: an async method.</summary>
    public class AsyncMethodDefinition : PausingMethodDefinition
    {
        [Nonterminal]
        public AsyncMethodDefinition([Keyword("async")] Token async, [SameLine] PropertyName name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(name, parameters, body, FunctionMode.Async) { }

        [Nonterminal]
        public AsyncMethodDefinition([Keyword("async")] Token async, [SameLine] PropertyName name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(name, Parameters.None, body, FunctionMode.Async) { }

        /// <summary><c>async *name(a, b) { ... }</c>: an async generator method.</summary>
        [Nonterminal]
        public AsyncMethodDefinition([Keyword("async")] Token async, [SameLine, Literal("*")] Token star, PropertyName name, [Literal("(")] Token leftBracket, Parameters parameters, [Literal(")")] Token rightBracket, Block body)
            : base(name, parameters, body, FunctionMode.AsyncGenerator) { }

        [Nonterminal]
        public AsyncMethodDefinition([Keyword("async")] Token async, [SameLine, Literal("*")] Token star, PropertyName name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(name, Parameters.None, body, FunctionMode.AsyncGenerator) { }
    }

    /// <summary><c>get name() { ... }</c>: reading the property calls the function, with the object as <c>this</c>.</summary>
    public class GetterDefinition : MethodLikeDefinition
    {
        [Nonterminal]
        public GetterDefinition([Keyword("get")] Token keyword, PropertyName name, [Literal("(")] Token leftBracket, [Literal(")")] Token rightBracket, Block body)
            : base(name, Parameters.None, body) { }

        internal override void Define(Context scope, IPropertyHolder target, bool enumerable)
        {
            IValue key = Name.Resolve(scope);
            target.DefineAccessor(key, CreateFunction(scope, target, "get " + PropertyName.FunctionName(key)), null, enumerable);
        }

        public override string ToString() => $"get {Name}() {{ ... }}";
    }

    /// <summary><c>set name(value) { ... }</c>: assigning to the property calls the function with the value.</summary>
    public class SetterDefinition : MethodLikeDefinition
    {
        [Nonterminal]
        public SetterDefinition([Keyword("set")] Token keyword, PropertyName name, [Literal("(")] Token leftBracket, BindingElement parameter, [Literal(")")] Token rightBracket, Block body)
            : base(name, Parameters.Single(parameter), body) { }

        internal override void Define(Context scope, IPropertyHolder target, bool enumerable)
        {
            IValue key = Name.Resolve(scope);
            target.DefineAccessor(key, null, CreateFunction(scope, target, "set " + PropertyName.FunctionName(key)), enumerable);
        }

        public override string ToString() => $"set {Name}({Parameters}) {{ ... }}";
    }
}

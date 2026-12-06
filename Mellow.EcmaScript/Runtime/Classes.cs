using Mellow.EcmaScript.Coroutines;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Syntax;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript;

public sealed partial class EcmaScriptRuntime
{
    private Completion ExecuteClassDeclaration(ClassDeclarationSyntax declaration, Frame frame)
    {
        string name = declaration.Name.Value!;
        IValue value = DefineClass(declaration.Definition, name, name, frame, declaration.Start);
        frame.Lexical.Initialize(name, value);
        return default;
    }

    private IValue DefineClass(ClassTailSyntax syntax, string? bindingName, string name, Frame outer, int start)
    {
        Slot<IValue> result = new(UndefinedValue.Instance);
        using IEnumerator<Suspension> steps = DefineResumableClass(syntax, bindingName, name, outer, start, result).GetEnumerator();
        if (steps.MoveNext()) throw new InvalidOperationException("A synchronous class evaluation cannot suspend.");
        return result.Value;
    }

    private IEnumerable<Suspension> DefineResumableClass(ClassTailSyntax syntax, string? bindingName, string name,
        Frame outer, int start, Slot<IValue> result)
    {
        EnvironmentRecord bindings = new(outer.Lexical);
        if (bindingName is not null) bindings.CreateLexical(bindingName, mutable: false);
        Frame frame = outer with { Lexical = bindings, Strict = true };

        IValue parent = realm.FunctionPrototype;
        IValue prototypeParent = realm.ObjectPrototype;
        bool derived = syntax.Heritage is not null;
        if (syntax.Heritage is not null)
        {
            Slot<IValue> baseClass = new(UndefinedValue.Instance);
            foreach (Suspension step in EvaluateResumable(syntax.Heritage, frame, baseClass)) yield return step;
            IValue heritage = baseClass.Value;
            if (heritage is NullValue)
                prototypeParent = NullValue.Instance;
            else
            {
                parent = CallOperations.RequireConstructor(heritage);
                prototypeParent = parent[new StringValue("prototype")];
                if (prototypeParent is not NullValue && !PropertyAccess.IsObject(prototypeParent))
                    throw EnvironmentRecord.Error("TypeError", "The base class has an invalid prototype");
            }
        }

        EnvironmentRecord privateBindings = new(bindings);
        foreach (string spelling in syntax.Body.PrivateNames)
        {
            string privateName = "#" + spelling;
            privateBindings.CreateLexical(privateName, mutable: false);
            privateBindings.Initialize(privateName, new PrivateName(privateName));
        }
        frame = frame with { Lexical = privateBindings };

        ObjectValue prototype = new(prototypeParent);
        ClassMethodSyntax? explicitConstructor = syntax.Body.Elements.OfType<ClassMethodSyntax>()
            .FirstOrDefault(method => method.Name.Property?.Name?.Value == "constructor");
        ScriptFunction? body = explicitConstructor is null ? null
            : CreateFunction(explicitConstructor.Parameters, explicitConstructor.Body, frame, name,
                homeObject: prototype, method: true);
        ClassConstructor constructor = new(this, name, parent, prototype, body, derived, frame,
            frame.Source[start..syntax.Body.End]);

        ObjectValue instancePrivateMethods = new(NullValue.Instance);
        ObjectValue staticPrivateMethods = new(NullValue.Instance);
        List<ClassField> instanceFields = [];
        List<(ClassField? Field, ClassStaticBlockSyntax? Block)> staticElements = [];

        foreach (IClassElementSyntax part in syntax.Body.Elements)
        {
            if (part is ClassStaticBlockSyntax block)
            {
                staticElements.Add((null, block));
                continue;
            }
            bool isStatic = part is StaticClassElementSyntax;
            IClassNamedElementSyntax? element = (part as StaticClassElementSyntax)?.Element ?? part as IClassNamedElementSyntax;
            if (element is null || ReferenceEquals(element, explicitConstructor)) continue;
            Slot<IValue> propertyKey = new(UndefinedValue.Instance);
            if (element.Name.PrivateName is Token token) propertyKey.Value = PrivateName(token, frame);
            else
                foreach (Suspension step in ReadResumablePropertyKey(element.Name.Property!, frame, propertyKey)) yield return step;
            IValue key = propertyKey.Value;
            if (element is ClassFieldSyntax field)
            {
                ClassField definition = new(key, field.Initializer);
                if (isStatic) staticElements.Add((definition, null));
                else instanceFields.Add(definition);
            }
            else if (element is ClassMethodSyntax method)
            {
                ObjectValue home = isStatic ? constructor : prototype;
                ObjectValue storage = key is PrivateName ? isStatic ? staticPrivateMethods : instancePrivateMethods : home;
                IFunction function = CreateFunction(method.Parameters, method.Body, frame, NameForKey(key),
                    homeObject: home, method: true, namePrefix: method.Accessor?.Value, flavor: method.Flavor,
                    sourceText: frame.Source[method.Start..method.Body.End]);
                PropertyDescriptor descriptor = method.Accessor?.Value switch
                {
                    "get" => new(Enumerable: false, Configurable: true, Get: function),
                    "set" => new(Enumerable: false, Configurable: true, Set: function),
                    _ => new(Enumerable: false, Configurable: true, Value: function, Writable: true),
                };
                ObjectOperations.Define(storage, key, descriptor);
            }
        }

        constructor.Fields = instanceFields;
        constructor.PrivateMethods = PrivateElements.Collect(instancePrivateMethods);
        if (bindingName is not null) bindings.Initialize(bindingName, constructor);
        foreach ((PrivateName key, PrivateElements.Slot slot) in PrivateElements.Collect(staticPrivateMethods))
            PrivateElements.Add(constructor, key, slot);

        frame = frame with
        {
            ThisValue = constructor, HomeObject = constructor, NewTarget = UndefinedValue.Instance,
            Construction = null, InFunction = false, InFieldInitializer = false,
        };
        foreach ((ClassField? field, ClassStaticBlockSyntax? staticBlock) in staticElements)
        {
            if (field is not null) InitializeField(constructor, field, frame);
            else
            {
                EnvironmentRecord scope = new(frame.Lexical);
                Frame blockFrame = frame with { Lexical = scope, Variable = scope };
                object[] statements = staticBlock!.Statements.ToArray();
                blockFrame = InstantiateBody(statements, blockFrame);
                ExecuteList(statements, blockFrame);
            }
        }
        result.Value = constructor;
    }

    private static string NameForKey(IValue key) => key switch
    {
        SymbolValue { Description: string description } => $"[{description}]",
        SymbolValue => "",
        PrivateName name => name.Description,
        _ => key.AsString(),
    };

    private sealed record ClassField(IValue Key, IAssignmentSyntax? Initializer);

    private void InitializeField(IValue target, ClassField field, Frame frame)
    {
        IValue value = field.Initializer is null ? UndefinedValue.Instance
            : EvaluateNamed(field.Initializer, frame with { InFieldInitializer = true }, NameForKey(field.Key));
        if (field.Key is PrivateName name) PrivateElements.Add(target, name, PrivateElements.Slot.Field(value));
        else if (!ObjectOperations.Define(target, field.Key, new PropertyDescriptor(true, true, value, true)))
            throw EnvironmentRecord.Error("TypeError", $"Cannot initialize class field '{field.Key}'");
    }

    private sealed class ClassConstructor : ObjectValue, IConstructor, IRealmFunction
    {
        private readonly EcmaScriptRuntime runtime;
        Realm IRealmFunction.Realm => runtime.realm;
        private readonly ScriptFunction? body;
        private readonly Frame fieldFrame;
        private readonly string sourceText;

        public ClassConstructor(EcmaScriptRuntime runtime, string name, IValue parent, ObjectValue prototype,
            ScriptFunction? body, bool derived, Frame frame, string sourceText) : base(parent)
        {
            this.runtime = runtime;
            this.body = body;
            this.sourceText = sourceText;
            IsDerived = derived;
            fieldFrame = frame with
            {
                HomeObject = prototype, NewTarget = UndefinedValue.Instance, Construction = null,
                InFunction = false, InFieldInitializer = true,
            };
            DefineDataProperty(new StringValue("length"), body is null ? new IntegerValue(0) : body[new StringValue("length")],
                false, false, true);
            DefineDataProperty(new StringValue("name"), new StringValue(name), false, false, true);
            DefineDataProperty(new StringValue("prototype"), prototype, false, false, false);
            prototype.DefineOwn(new StringValue("constructor"), this, enumerable: false);
        }

        public bool IsDerived { get; }
        public IReadOnlyList<ClassField> Fields { get; set; } = [];
        public IReadOnlyList<(PrivateName Name, PrivateElements.Slot Slot)> PrivateMethods { get; set; } = [];

        public IValue Call(IValue thisValue, IEnumerable<IValue> arguments)
        {
            using IDisposable scope = runtime.realm.Enter();
            throw EnvironmentRecord.Error("TypeError", "Class constructor requires 'new'");
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            StackGuard.Check();
            ClassConstruction construction = new(this, newTarget);
            IValue result;
            using (runtime.realm.Enter())
            using (ScriptOrModule.EnterIfPresent(fieldFrame.Origin))
            {
                if (!IsDerived)
                {
                    IValue prototype = newTarget[new StringValue("prototype")];
                    ObjectValue receiver = new(PropertyAccess.IsObject(prototype) ? prototype : CallOperations.RealmOf(newTarget).ObjectPrototype);
                    construction.Bind(receiver);
                }
                if (body is null) return IsDerived ? construction.Super(construction.SuperConstructor, arguments) : construction.Receiver;
                result = body.RunConstructor(this, arguments, newTarget, construction);
            }
            if (PropertyAccess.IsObject(result)) return result;
            if (IsDerived && result is not UndefinedValue)
                throw EnvironmentRecord.Error("TypeError", "Derived constructors may only return an object or undefined");
            return construction.Receiver is UninitialisedThis ? throw UninitialisedThis.Error() : construction.Receiver;
        }

        internal void InitializeInstance(IValue receiver)
        {
            foreach ((PrivateName key, PrivateElements.Slot slot) in PrivateMethods) PrivateElements.Add(receiver, key, slot);
            foreach (ClassField field in Fields) runtime.InitializeField(receiver, field, fieldFrame with { ThisValue = receiver });
        }

        public override string ToString() => sourceText;
    }

    private sealed class ClassConstruction(ClassConstructor constructor, IFunction newTarget)
    {
        public IValue Receiver { get; private set; } = UninitialisedThis.Instance;
        public bool IsDerived => constructor.IsDerived;
        public IValue SuperConstructor => constructor.Prototype;

        public IValue Super(IValue superConstructor, IReadOnlyList<IValue> arguments)
        {
            IFunction parent = CallOperations.RequireConstructor(superConstructor);
            IValue target = CallOperations.Construct(parent, arguments, newTarget);
            Bind(target);
            return target;
        }

        public void Bind(IValue target)
        {
            if (Receiver is not UninitialisedThis)
                throw EnvironmentRecord.Error("ReferenceError", "'super' has already initialized this");
            Receiver = target;
            constructor.InitializeInstance(target);
        }
    }
}

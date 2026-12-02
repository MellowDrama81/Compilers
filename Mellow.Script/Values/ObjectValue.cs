using Mellow.Script.Operators;

namespace Mellow.Script.Values
{
    public class ObjectValue : IValue, IPropertyHolder
    {
        public ObjectValue(IValue prototype)
        {
            Prototype = prototype;
        }

        // Ordered, so Object.keys and printing list properties in the order they were added, as in JavaScript. A value
        // can be an Accessor: a getter and setter rather than a value.
        private readonly OrderedDictionary<IValue, IValue> properties = new OrderedDictionary<IValue, IValue>();

        /// <summary>Keys that are skipped when listing properties, such as class methods and a prototype's <c>constructor</c>.</summary>
        private HashSet<IValue>? hidden;

        /// <summary>Data properties that can't be written: frozen, or defined with <c>writable: false</c>.</summary>
        private HashSet<IValue>? readOnly;

        /// <summary>Properties that can't be deleted or redefined: sealed, frozen, or defined with <c>configurable: false</c>.</summary>
        private HashSet<IValue>? fixedKeys;

        /// <summary>Whether properties can be added; false once the object is frozen, sealed or made non-extensible.</summary>
        public bool IsExtensible { get; private set; } = true;

        /// <summary>
        /// The object's own enumerable properties (not its prototype's), in the order they were added, with each getter's
        /// value read. The keys are collected first, so a getter that changes the object doesn't upset the walk.
        /// </summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties =>
            OwnKeys.ToArray().Select(key => new KeyValuePair<IValue, IValue>(key, Get(key, this)));

        /// <summary>The keys of the own enumerable properties, in order.</summary>
        internal IEnumerable<IValue> OwnKeys => hidden is null ? properties.Keys : properties.Keys.Where(key => !hidden.Contains(key));

        /// <summary>Every own key, enumerable or not, with whether it's enumerable.</summary>
        internal IEnumerable<(IValue Key, bool Enumerable)> AllOwnKeys => properties.Keys.Select(key => (key, hidden is null || !hidden.Contains(key)));

        internal bool HasOwn(IValue key) => properties.ContainsKey(key);

        /// <summary>The object properties are looked up on when this one doesn't have them; <c>Object.setPrototypeOf</c> can change it.</summary>
        public IValue Prototype { get; internal set; }

        public IValue this[IValue key]
        {
            get => Get(key, this);
            set => Set(key, value, this);
        }

        /// <summary>
        /// Reads a property, own or inherited. A getter is called with <paramref name="receiver"/> as <c>this</c>: the
        /// object the property was read from, which differs from this one when it's inherited, or read through <c>super</c>.
        /// </summary>
        internal IValue Get(IValue key, IValue receiver)
        {
            if (key is UndefinedValue) throw new Exception();
            for (ObjectValue current = this; ;)
            {
                if (current.properties.TryGetValue(key, out IValue? value))
                    return value is Accessor accessor ? accessor.Read(receiver) : value;
                switch (current.Prototype)
                {
                    case ObjectValue parent: current = parent; break;
                    case UndefinedValue or NullValue: return UndefinedValue.Instance;
                    case IValue other: return PropertyAccess.Get(other, key, receiver);
                }
            }
        }

        /// <summary>
        /// Writes a property. A setter anywhere on the prototype chain is called instead, with <paramref name="receiver"/>
        /// as <c>this</c>, as in JavaScript; a property with only a getter can't be written. Otherwise the property becomes
        /// an own property. As before, writing <c>undefined</c> removes it: objects don't hold <c>undefined</c>.
        /// </summary>
        internal void Set(IValue key, IValue value, IValue receiver)
        {
            if (key is UndefinedValue) throw new Exception();
            if (FindAccessor(key) is Accessor accessor)
            {
                accessor.Write(receiver, value, key);
                return;
            }

            bool exists = properties.ContainsKey(key);
            if (exists && readOnly is not null && readOnly.Contains(key))
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot assign to read only property '{ValueFormatter.FormatKey(key)}' of object"));
            if (!exists && !IsExtensible)
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot add property {ValueFormatter.FormatKey(key)}, object is not extensible"));
            // Writing undefined removes the property, which a sealed one can't allow.
            if (value is UndefinedValue && exists && fixedKeys is not null && fixedKeys.Contains(key))
                throw CannotDelete(key);
            DefineOwn(key, value, enumerable: !(hidden?.Contains(key) ?? false));
        }

        /// <summary>
        /// <c>delete obj[key]</c>: removes an own property, getter or setter, unless it's sealed or frozen (or defined with
        /// <c>configurable: false</c>), which is a <c>TypeError</c>.
        /// </summary>
        public void DeleteOwn(IValue key)
        {
            if (fixedKeys is not null && fixedKeys.Contains(key) && properties.ContainsKey(key)) throw CannotDelete(key);
            properties.Remove(key);
            hidden?.Remove(key);
            readOnly?.Remove(key);
        }

        private static ScriptException CannotDelete(IValue key) =>
            new ScriptException(new ErrorValue("TypeError", $"Cannot delete property '{ValueFormatter.FormatKey(key)}'"));

        /// <summary><c>Object.preventExtensions</c>: no properties can be added.</summary>
        internal void PreventExtensions() => IsExtensible = false;

        /// <summary><c>Object.seal</c>: no properties can be added or removed, though they can still be written.</summary>
        internal void Seal()
        {
            IsExtensible = false;
            foreach (IValue key in properties.Keys) (fixedKeys ??= new HashSet<IValue>()).Add(key);
        }

        /// <summary><c>Object.freeze</c>: no properties can be added, removed or written. Setters still run.</summary>
        internal void Freeze()
        {
            Seal();
            foreach (KeyValuePair<IValue, IValue> property in properties)
                if (property.Value is not Accessor) (readOnly ??= new HashSet<IValue>()).Add(property.Key);
        }

        internal bool IsSealed => !IsExtensible && properties.Keys.All(key => fixedKeys?.Contains(key) == true);

        internal bool IsFrozen => IsSealed && properties.All(property => property.Value is Accessor || readOnly?.Contains(property.Key) == true);

        /// <summary>
        /// <c>Object.getOwnPropertyDescriptor</c>: <c>{value, writable, enumerable, configurable}</c> for a data property,
        /// <c>{get, set, enumerable, configurable}</c> for an accessor, or <c>undefined</c> if there's no own property.
        /// </summary>
        internal IValue DescribeProperty(IValue key)
        {
            if (!properties.TryGetValue(key, out IValue? value)) return UndefinedValue.Instance;
            ObjectValue descriptor = Realm.NewObject();
            if (value is Accessor accessor)
            {
                descriptor[new StringValue("get")] = (IValue?)accessor.Getter ?? UndefinedValue.Instance;
                descriptor[new StringValue("set")] = (IValue?)accessor.Setter ?? UndefinedValue.Instance;
            }
            else
            {
                descriptor[new StringValue("value")] = value;
                descriptor[new StringValue("writable")] = BooleanValue.From(readOnly?.Contains(key) != true);
            }
            descriptor[new StringValue("enumerable")] = BooleanValue.From(hidden?.Contains(key) != true);
            descriptor[new StringValue("configurable")] = BooleanValue.From(fixedKeys?.Contains(key) != true);
            return descriptor;
        }

        /// <summary>
        /// <c>Object.defineProperty(obj, key, descriptor)</c>. For a new property, <c>writable</c>, <c>enumerable</c> and
        /// <c>configurable</c> default to false, as in JavaScript; for an existing one, what the descriptor leaves out
        /// stays as it was. A property that isn't configurable can't be redefined, except to change the value of a
        /// writable one or make it read-only.
        /// </summary>
        internal void DefineProperty(IValue key, IValue descriptor)
        {
            if (descriptor is not ObjectValue spec)
                throw new ScriptException(new ErrorValue("TypeError", $"Property description must be an object: {ValueFormatter.FormatNested(descriptor)}"));

            bool Has(string name) => spec.HasOwn(new StringValue(name)) || spec[new StringValue(name)] is not UndefinedValue;
            IValue Field(string name) => spec[new StringValue(name)];

            bool isAccessor = Has("get") || Has("set");
            if (isAccessor && (Has("value") || Has("writable")))
                throw new ScriptException(new ErrorValue("TypeError", "A property descriptor can't have both a value or writable and a get or set"));

            bool exists = properties.TryGetValue(key, out IValue? current);
            if (!exists && !IsExtensible)
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot define property {ValueFormatter.FormatKey(key)}, object is not extensible"));

            bool enumerable = Has("enumerable") ? Field("enumerable").AsBool() : exists && hidden?.Contains(key) != true;
            bool configurable = Has("configurable") ? Field("configurable").AsBool() : exists && fixedKeys?.Contains(key) != true;
            bool writable = Has("writable") ? Field("writable").AsBool() : exists && current is not Accessor && readOnly?.Contains(key) != true;

            if (exists && fixedKeys?.Contains(key) == true)
            {
                bool wasReadOnly = readOnly?.Contains(key) == true;
                bool changesValue = Has("value") && !Operators.Operations.SameValue(Field("value"), current!);
                if (configurable || enumerable != (hidden?.Contains(key) != true) || isAccessor != (current is Accessor)
                    || isAccessor || wasReadOnly && (writable || changesValue))
                    throw new ScriptException(new ErrorValue("TypeError", $"Cannot redefine property: {ValueFormatter.FormatKey(key)}"));
            }

            if (isAccessor)
            {
                Accessor? existing = current as Accessor;
                properties[key] = new Accessor(
                    Has("get") ? Field("get") as IFunction : existing?.Getter,
                    Has("set") ? Field("set") as IFunction : existing?.Setter);
                readOnly?.Remove(key);
            }
            else
            {
                if (Has("value")) properties[key] = Field("value");
                else if (current is Accessor) properties.Remove(key);
                if (writable) readOnly?.Remove(key);
                else (readOnly ??= new HashSet<IValue>()).Add(key);
            }

            SetEnumerable(key, enumerable);
            if (configurable) fixedKeys?.Remove(key);
            else (fixedKeys ??= new HashSet<IValue>()).Add(key);
        }

        private Accessor? FindAccessor(IValue key)
        {
            for (IValue current = this; current is ObjectValue owner; current = owner.Prototype)
            {
                if (owner.properties.TryGetValue(key, out IValue? value)) return value as Accessor;
            }
            return null;
        }

        /// <summary>Makes <paramref name="key"/> an own data property, replacing any accessor, without calling a setter.</summary>
        public void DefineOwn(IValue key, IValue value, bool enumerable = true)
        {
            if (value is UndefinedValue)
            {
                properties.Remove(key);
                hidden?.Remove(key);
                return;
            }
            properties[key] = value;
            SetEnumerable(key, enumerable);
        }

        /// <summary>
        /// Gives <paramref name="key"/> a getter or a setter, as <c>get x() {}</c> and <c>set x(v) {}</c> do. Defining one
        /// keeps the other, if the property already had it.
        /// </summary>
        public void DefineAccessor(IValue key, IFunction? getter, IFunction? setter, bool enumerable = true)
        {
            Accessor? existing = properties.TryGetValue(key, out IValue? current) ? current as Accessor : null;
            properties[key] = new Accessor(getter ?? existing?.Getter, setter ?? existing?.Setter);
            SetEnumerable(key, enumerable);
        }

        private void SetEnumerable(IValue key, bool enumerable)
        {
            if (enumerable) hidden?.Remove(key);
            else (hidden ??= new HashSet<IValue>()).Add(key);
        }

        public bool Equals(IValue? other) => other == this;

        /// <summary>
        /// <c>{a: 1}</c>, with the class name in front for an instance of a class or constructor function, as Node prints it:
        /// <c>Point {x: 1, y: 2}</c>. A getter or setter shows as <c>[Getter]</c>, <c>[Setter]</c> or <c>[Getter/Setter]</c>.
        /// </summary>
        public override string ToString()
        {
            string prefix = Prototype is ObjectValue prototype
                && prototype.properties.TryGetValue(new StringValue("constructor"), out IValue? constructor)
                && constructor is FunctionValue { Name.Length: > 0 } function
                ? function.Name + " "
                : "";
            return ValueFormatter.FormatContainer(this, prefix + "{", "}", prefix + "{...}",
                OwnKeys.Select(key => $"{ValueFormatter.FormatKey(key)}: {Describe(properties[key])}"));
        }

        private static string Describe(IValue value) => value is Accessor accessor ? accessor.ToString() : ValueFormatter.FormatNested(value);
    }

    /// <summary>Something properties can be defined on directly, as object literals and classes do.</summary>
    public interface IPropertyHolder : IValue
    {
        void DefineOwn(IValue key, IValue value, bool enumerable = true);
        void DeleteOwn(IValue key);
        void DefineAccessor(IValue key, IFunction? getter, IFunction? setter, bool enumerable = true);
    }

    /// <summary>A property defined by a getter, a setter or both, as stored in an object.</summary>
    internal sealed class Accessor : IValue
    {
        public Accessor(IFunction? getter, IFunction? setter)
        {
            Getter = getter;
            Setter = setter;
        }

        public IFunction? Getter { get; }
        public IFunction? Setter { get; }

        /// <summary>The getter's result, or <c>undefined</c> if there's only a setter.</summary>
        public IValue Read(IValue receiver) => Getter?.Call(receiver, Array.Empty<IValue>()) ?? UndefinedValue.Instance;

        public void Write(IValue receiver, IValue value, IValue key)
        {
            if (Setter is null)
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot set property {ValueFormatter.FormatKey(key)}, which has only a getter"));
            Setter.Call(receiver, new[] { value });
        }

        public IValue this[IValue key] { get => UndefinedValue.Instance; set { } }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => Getter is null ? "[Setter]" : Setter is null ? "[Getter]" : "[Getter/Setter]";
    }

    /// <summary>Reading properties with a separate receiver, for getters reached through a prototype or <c>super</c>.</summary>
    internal static class PropertyAccess
    {
        public static IValue Get(IValue owner, IValue key, IValue receiver) => owner switch
        {
            ObjectValue obj => obj.Get(key, receiver),
            FunctionValue function => function.Get(key, receiver),
            _ => owner[key],
        };

        /// <summary>The prototype of a value, as <c>Object.getPrototypeOf</c> and <c>instanceof</c> see it.</summary>
        public static IValue PrototypeOf(IValue value) => value switch
        {
            ObjectValue obj => obj.Prototype,
            ErrorValue error => error.Prototype,
            FunctionValue function => function.StaticParent ?? NullValue.Instance,
            ProxyValue proxy => proxy.Prototype,
            _ => NullValue.Instance,
        };

        /// <summary>Whether a value is an object rather than a primitive, so a constructor that returns it replaces <c>this</c>.</summary>
        public static bool IsObject(IValue? value) =>
            value is not (null or NullValue or UndefinedValue or IntegerValue or NumberValue or StringValue or CharacterValue or BooleanValue or SymbolValue or BigIntValue);
    }
}

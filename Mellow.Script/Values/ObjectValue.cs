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

        public IValue Prototype { get; }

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
            DefineOwn(key, value, enumerable: !(hidden?.Contains(key) ?? false));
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
            _ => NullValue.Instance,
        };

        /// <summary>Whether a value is an object rather than a primitive, so a constructor that returns it replaces <c>this</c>.</summary>
        public static bool IsObject(IValue? value) =>
            value is not (null or NullValue or UndefinedValue or IntegerValue or NumberValue or StringValue or CharacterValue or BooleanValue);
    }
}

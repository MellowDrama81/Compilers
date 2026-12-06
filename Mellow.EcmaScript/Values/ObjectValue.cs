using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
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

        /// <summary>This object's entries in WeakMaps and WeakSets (see <see cref="WeakEntries"/>).</summary>
        internal WeakEntries? WeakCollectionEntries;

        /// <summary>Data properties that can't be written: frozen, or defined with <c>writable: false</c>.</summary>
        private HashSet<IValue>? readOnly;

        /// <summary>Properties that can't be deleted or redefined: sealed, frozen, or defined with <c>configurable: false</c>.</summary>
        private HashSet<IValue>? fixedKeys;

        /// <summary>Whether properties can be added; false once the object is frozen, sealed or made non-extensible.</summary>
        public bool IsExtensible { get; private set; } = true;
        internal bool HasImmutablePrototype { get; init; }

        /// <summary>
        /// The object's own enumerable properties (not its prototype's), in the order they were added, with each getter's
        /// value read. The keys are collected first, so a getter that changes the object doesn't upset the walk.
        /// </summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties =>
            OwnKeys.ToArray().Select(key => new KeyValuePair<IValue, IValue>(key, Get(key, this)));

        /// <summary>The keys of the own enumerable properties, in order.</summary>
        internal IEnumerable<IValue> OwnKeys => KeysInOrder.Where(key => hidden?.Contains(key) != true);

        /// <summary>Every own key, enumerable or not, with whether it's enumerable.</summary>
        internal IEnumerable<(IValue Key, bool Enumerable)> AllOwnKeys => KeysInOrder.Select(key => (key, hidden?.Contains(key) != true));

        private IEnumerable<IValue> KeysInOrder => !Realm.Current.IsStandards ? properties.Keys :
            properties.Keys.Select(key => (Key: key, Index: ObjectOperations.ArrayIndex(key)))
                .OrderBy(entry => entry.Index).ThenBy(entry => entry.Key is SymbolValue).Select(entry => entry.Key);

        internal bool HasOwn(IValue key) => properties.ContainsKey(key);

        internal bool IsConfigurable(IValue key) => fixedKeys?.Contains(key) != true;

        internal bool CanDeclareGlobalFunction(IValue key) =>
            !properties.TryGetValue(key, out IValue? existing) ? IsExtensible
            : IsConfigurable(key) || existing is not Accessor && readOnly?.Contains(key) != true && hidden?.Contains(key) != true;

        internal void DefineDataProperty(IValue key, IValue value, bool writable, bool enumerable, bool configurable)
        {
            DefineOwn(key, value, enumerable);
            if (writable) readOnly?.Remove(key);
            else (readOnly ??= new HashSet<IValue>()).Add(key);
            if (configurable) fixedKeys?.Remove(key);
            else (fixedKeys ??= new HashSet<IValue>()).Add(key);
        }

        internal bool TrySet(IValue key, IValue value, IValue receiver)
        {
            if (!properties.TryGetValue(key, out IValue? existing) && PropertyAccess.IsObject(Prototype))
                return ObjectOperations.Set(Prototype, key, value, receiver);
            if (existing is Accessor accessor)
            {
                if (accessor.Setter is null) return false;
                accessor.Setter.Call(receiver, new[] { value });
                return true;
            }
            if (existing is not null && readOnly?.Contains(key) == true) return false;
            ObjectValue? target = ObjectOperations.Store(receiver);
            if (target is null || receiver is Builtins.TypedArrayValue { IsExotic: true })
                return receiver is ProxyValue or ListValue { IsExotic: true } or Builtins.TypedArrayValue { IsExotic: true } or
                    ModuleNamespaceValue { IsStandard: true } &&
                ObjectOperations.SetReceiverData(receiver, key, value);
            if (target.properties.TryGetValue(key, out IValue? own))
            {
                if (own is Accessor || target.readOnly?.Contains(key) == true) return false;
                target.WriteOwnData(key, value);
                return true;
            }
            if (!target.IsExtensible) return false;
            target.DefineOwn(key, value);
            return true;
        }

        internal bool TryDelete(IValue key)
        {
            if (HasOwn(key) && !IsConfigurable(key)) return false;
            DeleteOwn(key);
            return true;
        }

        /// <summary>Every own property as stored: a getter or setter is its <see cref="Accessor"/>, not read.</summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> RawOwnProperties => properties;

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
                    return value is Accessor accessor ? accessor.Read(receiver) : current.ReadOwnData(key, value);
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
        /// an own property, even when the value is <c>undefined</c>.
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
            DefineOwn(key, value, enumerable: !(hidden?.Contains(key) ?? false));
        }

        /// <summary>
        /// <c>delete obj[key]</c>: removes an own property, getter or setter, unless it's sealed or frozen (or defined with
        /// <c>configurable: false</c>), which is a <c>TypeError</c>.
        /// </summary>
        public virtual void DeleteOwn(IValue key)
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
        internal PropertyDescriptor? GetOwnDescriptor(IValue key)
        {
            if (!properties.TryGetValue(key, out IValue? value)) return null;
            bool enumerable = hidden?.Contains(key) != true;
            bool configurable = IsConfigurable(key);
            return value is Accessor accessor
                ? new PropertyDescriptor(enumerable, configurable, Get: (IValue?)accessor.Getter ?? UndefinedValue.Instance,
                    Set: (IValue?)accessor.Setter ?? UndefinedValue.Instance)
                : new PropertyDescriptor(enumerable, configurable, ReadOwnData(key, value), readOnly?.Contains(key) != true);
        }

        internal virtual IValue ReadOwnData(IValue key, IValue value) => value;

        internal virtual void WriteOwnData(IValue key, IValue value) => properties[key] = value;

        /// <summary>
        /// <c>Object.defineProperty(obj, key, descriptor)</c>. For a new property, <c>writable</c>, <c>enumerable</c> and
        /// <c>configurable</c> default to false, as in JavaScript; for an existing one, what the descriptor leaves out
        /// stays as it was. A property that isn't configurable can't be redefined, except to change the value of a
        /// writable one or make it read-only.
        /// </summary>
        internal virtual bool TryDefineProperty(IValue key, PropertyDescriptor descriptor)
        {
            PropertyDescriptor? current = GetOwnDescriptor(key);
            if (!descriptor.IsCompatible(IsExtensible, current)) return false;
            PropertyDescriptor applied = descriptor.Complete(current);
            IValue value = applied.IsAccessor ? new Accessor(applied.Get as IFunction, applied.Set as IFunction) : applied.Value!;
            DefineDataProperty(key, value, applied.Writable != false, applied.Enumerable == true, applied.Configurable == true);
            return true;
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
            Builtins.BoundFunction { OwnPropertyStore: { } store } => store.Get(key, receiver),
            GeneratorValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            AsyncGeneratorValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            PromiseValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            IteratorValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            MapValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            SetValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            WeakMapValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            WeakSetValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            Builtins.WeakRefValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            Builtins.FinalizationRegistryValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            NativeFunction native when Realm.Current.IsStandards => Realm.Current.NativeProperties(native).Get(key, receiver),
            NamespaceValue ns when Realm.Current.IsStandards => Realm.Current.NamespaceProperties(ns).Get(key, receiver),
            DateValue date when Realm.Current.IsStandards => date.OwnPropertyStore.Get(key, receiver),
            RegexValue regex when Realm.Current.IsStandards => regex.OwnPropertyStore.Get(key, receiver),
            ErrorValue { IsStandard: true } error => error.OwnPropertyStore.Get(key, receiver),
            ProxyValue proxy => proxy.Get(key, receiver),
            ListValue { IsExotic: true } list => list.Get(key, receiver),
            Builtins.TypedArrayValue { IsExotic: true } typed => typed.Get(key, receiver),
            Builtins.ArrayBufferValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            Builtins.DataViewValue { OwnPropertyStore: { } store } => store.Get(key, receiver),
            BooleanValue when Realm.Current.IsStandards => Realm.Current.BooleanPrototype.Get(key, receiver),
            IntegerValue or NumberValue when Realm.Current.IsStandards => Realm.Current.NumberPrototype.Get(key, receiver),
            _ => owner[IndexedKey(owner, key)],
        };

        internal static IValue IndexedKey(IValue owner, IValue key) => owner is ListValue or StringValue or Builtins.TypedArrayValue &&
            key is StringValue text && long.TryParse(text.Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out long index) &&
            index.ToString(System.Globalization.CultureInfo.InvariantCulture) == text.Value
                ? new IntegerValue(index) : key;

        /// <summary>The prototype of a value, as <c>Object.getPrototypeOf</c> and <c>instanceof</c> see it.</summary>
        public static IValue PrototypeOf(IValue value) => value switch
        {
            ObjectValue obj => obj.Prototype,
            ErrorValue error => error.IsStandard ? error.OwnPropertyStore.Prototype : error.Prototype,
            FunctionValue function => function.StaticParent ?? NullValue.Instance,
            Builtins.BoundFunction { OwnPropertyStore: { } store } => store.Prototype,
            GeneratorValue { OwnPropertyStore: { } store } => store.Prototype,
            AsyncGeneratorValue { OwnPropertyStore: { } store } => store.Prototype,
            PromiseValue { OwnPropertyStore: { } store } => store.Prototype,
            IteratorValue { OwnPropertyStore: { } store } => store.Prototype,
            MapValue { OwnPropertyStore: { } store } => store.Prototype,
            SetValue { OwnPropertyStore: { } store } => store.Prototype,
            WeakMapValue { OwnPropertyStore: { } store } => store.Prototype,
            WeakSetValue { OwnPropertyStore: { } store } => store.Prototype,
            Builtins.WeakRefValue { OwnPropertyStore: { } store } => store.Prototype,
            Builtins.FinalizationRegistryValue { OwnPropertyStore: { } store } => store.Prototype,
            NativeFunction native when Realm.Current.IsStandards => Realm.Current.NativeProperties(native).Prototype,
            NamespaceValue ns when Realm.Current.IsStandards => Realm.Current.NamespaceProperties(ns).Prototype,
            DateValue date when Realm.Current.IsStandards => date.OwnPropertyStore.Prototype,
            RegexValue regex when Realm.Current.IsStandards => regex.OwnPropertyStore.Prototype,
            ProxyValue proxy => proxy.Prototype,
            ListValue { IsExotic: true } list => list.ArrayPrototype,
            Builtins.TypedArrayValue { IsExotic: true } typed => typed.OwnPropertyStore.Prototype,
            Builtins.ArrayBufferValue { OwnPropertyStore: { } store } => store.Prototype,
            Builtins.DataViewValue { OwnPropertyStore: { } store } => store.Prototype,
            _ => NullValue.Instance,
        };

        /// <summary>Whether a value is an object rather than a primitive, so a constructor that returns it replaces <c>this</c>.</summary>
        public static bool IsObject(IValue? value) =>
            value is not (null or NullValue or UndefinedValue or IntegerValue or NumberValue or StringValue or CharacterValue or BooleanValue or SymbolValue or BigIntValue);
    }
}

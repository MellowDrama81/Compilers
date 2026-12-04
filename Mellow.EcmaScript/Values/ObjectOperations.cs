using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// The object-level operations that <c>Object</c> and <c>Reflect</c> share, done on any kind of value: an ordinary
    /// object, a function's own properties, a list, or a proxy, whose handler can trap each one (see
    /// <see cref="ProxyValue"/>). Each reports failure by returning false, as <c>Reflect</c> does; <c>Object</c> turns
    /// that into a <c>TypeError</c>.
    /// </summary>
    internal static class ObjectOperations
    {
        /// <summary>Where an object's own properties are kept, if it has a store of them.</summary>
        public static ObjectValue? Store(IValue value) => value switch
        {
            ObjectValue obj => obj,
            FunctionValue function => function.OwnPropertyStore,
            Builtins.BoundFunction bound => bound.OwnPropertyStore,
            GeneratorValue generator => generator.OwnPropertyStore,
            AsyncGeneratorValue generator => generator.OwnPropertyStore,
            PromiseValue promise => promise.OwnPropertyStore,
            IteratorValue iterator => iterator.OwnPropertyStore,
            MapValue map => map.OwnPropertyStore,
            SetValue set => set.OwnPropertyStore,
            WeakMapValue map => map.OwnPropertyStore,
            WeakSetValue set => set.OwnPropertyStore,
            Builtins.WeakRefValue reference => reference.OwnPropertyStore,
            Builtins.FinalizationRegistryValue registry => registry.OwnPropertyStore,
            NativeFunction native when Realm.Current.IsStandards => Realm.Current.NativeProperties(native),
            NamespaceValue ns when Realm.Current.IsStandards => Realm.Current.NamespaceProperties(ns),
            DateValue date when Realm.Current.IsStandards => date.OwnPropertyStore,
            RegexValue regex when Realm.Current.IsStandards => regex.OwnPropertyStore,
            ErrorValue { IsStandard: true } error => error.OwnPropertyStore,
            Builtins.TypedArrayValue { IsExotic: true } typed => typed.OwnPropertyStore,
            Builtins.ArrayBufferValue buffer => buffer.OwnPropertyStore,
            Builtins.DataViewValue view => view.OwnPropertyStore,
            _ => null,
        };

        public static bool Set(IValue value, IValue key, IValue item, IValue receiver)
        {
            if (value is ProxyValue proxy) return proxy.Set(key, item, receiver);
            if (value is ModuleNamespaceValue { IsStandard: true }) return false;
            if (value is ListValue { IsExotic: true } list) return list.TrySet(key, item, receiver);
            if (value is Builtins.TypedArrayValue { IsExotic: true } typed) return typed.TrySet(key, item, receiver);
            if (Store(value) is ObjectValue store) return store.TrySet(key, item, receiver);
            if (!PropertyAccess.IsObject(value)) return false;
            value[PropertyAccess.IndexedKey(value, key)] = item;
            return true;
        }

        public static bool Delete(IValue value, IValue key) =>
            value is ModuleNamespaceValue { IsStandard: true } module ? !module.Has(key) :
            value is ListValue { IsExotic: true } list ? list.TryDelete(key) :
            value is Builtins.TypedArrayValue { IsExotic: true } typed ? typed.TryDelete(key) :
            Store(value) is ObjectValue store ? store.TryDelete(key) : Operations.Delete(value, PropertyAccess.IndexedKey(value, key));

        internal static bool SetReceiverData(IValue receiver, IValue key, IValue value)
        {
            if (receiver is ProxyValue proxy) return proxy.SetReceiverProperty(key, value);
            if (!PropertyAccess.IsObject(receiver)) return false;
            PropertyDescriptor? own = GetOwnDescriptor(receiver, key);
            if (own is { IsAccessor: true } or { Writable: false }) return false;
            return Define(receiver, key, own is null
                ? new PropertyDescriptor(true, true, value, true) : new PropertyDescriptor(Value: value), throwing: false);
        }

        internal static uint ArrayIndex(IValue key) =>
            key is StringValue text && uint.TryParse(text.Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out uint index) &&
            index.ToString(System.Globalization.CultureInfo.InvariantCulture) == text.Value ? index : uint.MaxValue;

        internal static IValue ToPropertyKey(IValue key)
        {
            IValue primitive = Conversions.ToPrimitive(key, PrimitiveHint.String);
            return primitive is SymbolValue or StringValue ? primitive : new StringValue(primitive.AsString());
        }

        /// <summary><c>getOwnPropertyDescriptor</c>: the descriptor, or <c>undefined</c> if there's no such own property.</summary>
        public static IValue Describe(IValue value, IValue key) =>
            GetOwnDescriptor(value, key)?.ToObject() ?? (IValue)UndefinedValue.Instance;

        internal static PropertyDescriptor? GetOwnDescriptor(IValue value, IValue key) => value switch
        {
            ProxyValue proxy => proxy.GetOwnPropertyDescriptor(key),
            ModuleNamespaceValue { IsStandard: true } module => module.GetOwnDescriptor(key),
            ListValue list => list.GetOwnDescriptor(key),
            Builtins.TypedArrayValue { IsExotic: true } typed => typed.GetOwnDescriptor(key),
            _ => Store(value)?.GetOwnDescriptor(key),
        };

        internal static IEnumerable<IValue> EnumerableOwnKeys(IValue value, bool stringsOnly = false)
        {
            foreach (IValue key in Reflection.OwnKeys(value, includeHidden: true).ToArray())
                if ((!stringsOnly || key is StringValue) && GetOwnDescriptor(value, key)?.Enumerable == true)
                    yield return key;
        }

        internal static IValue DefineProperties(IValue target, IValue attributes)
        {
            if (!PropertyAccess.IsObject(target))
                throw new ScriptException(new ErrorValue("TypeError", "Object.defineProperties called on non-object"));
            IValue descriptors = Conversions.ToObject(attributes);
            var definitions = EnumerableOwnKeys(descriptors)
                .Select(key => (Key: key, Descriptor: PropertyDescriptor.FromObject(PropertyAccess.Get(descriptors, key, descriptors))))
                .ToArray();
            foreach ((IValue key, PropertyDescriptor descriptor) in definitions)
                if (!Define(target, key, descriptor))
                    throw new ScriptException(new ErrorValue("TypeError", $"Cannot redefine property: {ValueFormatter.FormatKey(key)}"));
            return target;
        }

        /// <summary><c>defineProperty</c>. An ordinary object throws its own <c>TypeError</c> when the definition isn't allowed.</summary>
        public static bool Define(IValue value, IValue key, IValue descriptor, bool throwing = true) =>
            Define(value, key, PropertyDescriptor.FromObject(descriptor), throwing);

        internal static bool Define(IValue value, IValue key, PropertyDescriptor descriptor, bool throwing = true)
        {
            if (value is ProxyValue proxy) return proxy.DefineProperty(key, descriptor);
            bool defined = value switch
            {
                ListValue { IsExotic: true } list => list.TryDefine(key, descriptor),
                ModuleNamespaceValue { IsStandard: true } module => module.TryDefine(key, descriptor),
                Builtins.TypedArrayValue { IsExotic: true } typed => typed.TryDefine(key, descriptor),
                _ => Store(value)?.TryDefineProperty(key, descriptor) ??
                    throw new ScriptException(new ErrorValue("TypeError", "Object.defineProperty called on non-object")),
            };
            if (!defined && throwing)
                throw new ScriptException(new ErrorValue("TypeError", $"Cannot redefine property: {ValueFormatter.FormatKey(key)}"));
            return defined;
        }

        /// <summary>
        /// <c>setPrototypeOf</c>: false if the object isn't extensible or the change would make a cycle. With
        /// <paramref name="throwing"/>, those are <c>TypeError</c>s instead, with JavaScript's messages.
        /// </summary>
        public static bool SetPrototype(IValue value, IValue prototype, bool throwing)
        {
            if (value is ProxyValue proxy) return proxy.SetPrototype(prototype);
            if (value is ModuleNamespaceValue { IsStandard: true })
                return CanSetPrototype(value, NullValue.Instance, prototype, throwing);
            if (value is ListValue { IsExotic: true } list)
            {
                if (!CanSetPrototype(list, list.ArrayPrototype, prototype, throwing)) return false;
                list.ArrayPrototype = prototype;
                return true;
            }
            if (Store(value) is not ObjectValue target) return true;
            IValue normalised = prototype is NullValue ? UndefinedValue.Instance : prototype;
            if (!CanSetPrototype(value, target.Prototype, normalised, throwing)) return false;
            target.Prototype = normalised;
            return true;
        }

        private static bool CanSetPrototype(IValue target, IValue currentPrototype, IValue prototype, bool throwing)
        {
            if (ReferenceEquals(currentPrototype, prototype) || Operations.IsNullish(currentPrototype) && Operations.IsNullish(prototype)) return true;
            if (Store(target)?.HasImmutablePrototype == true || !IsExtensible(target))
                return throwing ? throw new ScriptException(new ErrorValue("TypeError", "Cannot set the prototype of an object that isn't extensible")) : false;
            for (IValue current = prototype; current is not ProxyValue && PropertyAccess.IsObject(current);
                current = PropertyAccess.PrototypeOf(current))
                if (ReferenceEquals(current, target))
                    return throwing ? throw new ScriptException(new ErrorValue("TypeError", "Cyclic __proto__ value")) : false;
            return true;
        }

        /// <summary><c>isExtensible</c>: whether properties can be added. Values that aren't objects can't have any.</summary>
        public static bool IsExtensible(IValue value) => value switch
        {
            ProxyValue proxy => proxy.IsExtensible(),
            ModuleNamespaceValue { IsStandard: true } => false,
            ListValue list => list.Integrity == ListIntegrity.None,
            _ => Store(value)?.IsExtensible ?? PropertyAccess.IsObject(value),
        };

        /// <summary><c>preventExtensions</c>.</summary>
        public static bool PreventExtensions(IValue value)
        {
            switch (value)
            {
                case ProxyValue proxy:
                    return proxy.PreventExtensions();
                case ListValue list:
                    if (list.Integrity == ListIntegrity.None) list.Integrity = ListIntegrity.NoExtensions;
                    return true;
                case Builtins.TypedArrayValue { IsExotic: true } typed when !typed.HasFixedIndices:
                    return false;
                default:
                    Store(value)?.PreventExtensions();
                    return true;
            }
        }

        internal static void SetIntegrityLevel(IValue value, ListIntegrity level)
        {
            if (!PropertyAccess.IsObject(value)) return;
            if (value is ListValue list)
            {
                if (list.Integrity < level) list.Integrity = level;
                return;
            }
            if (value is not Builtins.TypedArrayValue && Store(value) is ObjectValue store)
            {
                if (level == ListIntegrity.Frozen) store.Freeze();
                else store.Seal();
                return;
            }
            if (!PreventExtensions(value)) throw IntegrityError();
            foreach (IValue key in Reflection.OwnKeys(value, includeHidden: true).ToArray())
            {
                PropertyDescriptor update = new(Configurable: false);
                if (level == ListIntegrity.Frozen)
                {
                    PropertyDescriptor? current = GetOwnDescriptor(value, key);
                    if (current is null) continue;
                    if (current.Value.IsData) update = update with { Writable = false };
                }
                if (!Define(value, key, update, throwing: false)) throw IntegrityError();
            }
        }

        internal static bool TestIntegrityLevel(IValue value, ListIntegrity level)
        {
            if (!PropertyAccess.IsObject(value)) return true;
            if (IsExtensible(value)) return false;
            foreach (IValue key in Reflection.OwnKeys(value, includeHidden: true).ToArray())
            {
                PropertyDescriptor? current = GetOwnDescriptor(value, key);
                if (current?.Configurable == true || level == ListIntegrity.Frozen && current?.Writable == true) return false;
            }
            return true;
        }

        private static ScriptException IntegrityError() => new(new ErrorValue("TypeError", "Cannot change the object's integrity level"));
    }
}

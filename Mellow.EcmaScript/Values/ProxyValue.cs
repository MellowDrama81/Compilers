using Mellow.EcmaScript.Operators;

namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// A proxy, made by <c>new Proxy(target, handler)</c>: it behaves like <c>target</c>, except that each operation the
    /// handler has a trap for calls the trap instead. The traps supported are <c>get</c>, <c>set</c>, <c>has</c>
    /// (<c>in</c>), <c>deleteProperty</c>, <c>ownKeys</c> (<c>Object.keys</c>, <c>for…in</c>, spread),
    /// <c>getPrototypeOf</c> (<c>instanceof</c>), <c>setPrototypeOf</c>, <c>getOwnPropertyDescriptor</c>,
    /// <c>defineProperty</c>, <c>isExtensible</c>, <c>preventExtensions</c>, and, for a function target, <c>apply</c>
    /// and <c>construct</c>.
    /// </summary>
    public class ProxyValue : IValue
    {
        public ProxyValue(IValue target, ObjectValue handler) : this(target, (IValue)handler) { }

        internal ProxyValue(IValue target, IValue handler)
        {
            this.target = target;
            this.handler = handler;
        }

        private IValue? target;
        private IValue? handler;

        /// <summary>The object it stands in for.</summary>
        public IValue Target => target ?? throw Revoked("use");

        /// <summary>Makes every later use of the proxy a <c>TypeError</c>, as <c>Proxy.revocable</c>'s <c>revoke()</c> does.</summary>
        internal void Revoke()
        {
            target = null;
            handler = null;
        }

        private static ScriptException Revoked(string operation) =>
            new ScriptException(new ErrorValue("TypeError", $"Cannot perform '{operation}' on a proxy that has been revoked"));

        /// <summary>The handler's trap called <paramref name="name"/>, or null to do the operation on the target.</summary>
        protected IFunction? Trap(string name) => Trap(name, out _, out _);

        protected IFunction? Trap(string name, out IValue current, out IValue trapHandler)
        {
            trapHandler = handler ?? throw Revoked(name);
            current = Target;
            IValue trap = trapHandler[new StringValue(name)];
            return trap switch
            {
                IFunction function => function,
                UndefinedValue or NullValue => null,
                _ => throw new ScriptException(new ErrorValue("TypeError", $"The proxy's '{name}' trap is not a function")),
            };
        }

        protected IValue CallTrap(IFunction trap, params IValue[] arguments) => trap.Call(handler!, arguments);

        public IValue this[IValue key]
        {
            get => Get(key, this);
            set
            {
                if (!Set(key, value, this))
                    throw InvalidTrap("set", $"returned falsish for property '{ValueFormatter.FormatKey(key)}'");
            }
        }

        internal IValue Get(IValue key, IValue receiver)
        {
            IFunction? trap = Trap("get", out IValue current, out IValue trapHandler);
            if (trap is null) return PropertyAccess.Get(current, key, receiver);
            IValue result = trap.Call(trapHandler, [current, key, receiver]);
            PropertyDescriptor? descriptor = ObjectOperations.GetOwnDescriptor(current, key);
            if (descriptor is { Configurable: false } fixedProperty &&
                (fixedProperty.Writable == false && !Operations.SameValue(result, fixedProperty.Value!) ||
                 fixedProperty.Get is UndefinedValue && result is not UndefinedValue))
                throw InvalidTrap("get", $"returned an incompatible value for '{key}'");
            return result;
        }

        internal bool Set(IValue key, IValue value, IValue receiver)
        {
            IFunction? trap = Trap("set", out IValue current, out IValue trapHandler);
            if (trap is null) return ObjectOperations.Set(current, key, value, receiver);
            if (!trap.Call(trapHandler, [current, key, value, receiver]).AsBool()) return false;
            PropertyDescriptor? descriptor = ObjectOperations.GetOwnDescriptor(current, key);
            if (descriptor is { Configurable: false } fixedProperty &&
                (fixedProperty.Writable == false && !Operations.SameValue(value, fixedProperty.Value!) ||
                 fixedProperty.Set is UndefinedValue))
                throw InvalidTrap("set", $"reported success for the fixed property '{key}'");
            return true;
        }

        internal bool SetReceiverProperty(IValue key, IValue value)
        {
            PropertyDescriptor? descriptor = GetOwnPropertyDescriptor(key);
            if (descriptor is null) return DefineProperty(key, new PropertyDescriptor(true, true, value, true));
            if (descriptor.Value.IsAccessor || descriptor.Value.Writable == false) return false;
            return DefineProperty(key, new PropertyDescriptor(Value: value));
        }

        /// <summary><c>key in proxy</c>.</summary>
        internal bool Has(IValue key)
        {
            IFunction? trap = Trap("has", out IValue current, out IValue trapHandler);
            if (trap is null) return Operations.In(key, current);
            if (trap.Call(trapHandler, [current, key]).AsBool()) return true;
            EnsureMayHide(current, key, "has");
            return false;
        }

        /// <summary><c>delete proxy[key]</c>.</summary>
        internal bool Delete(IValue key)
        {
            IFunction? trap = Trap("deleteProperty", out IValue current, out IValue trapHandler);
            if (trap is null) return ObjectOperations.Delete(current, key);
            if (!trap.Call(trapHandler, [current, key]).AsBool()) return false;
            EnsureMayHide(current, key, "deleteProperty");
            return true;
        }

        private static void EnsureMayHide(IValue target, IValue key, string operation)
        {
            PropertyDescriptor? descriptor = ObjectOperations.GetOwnDescriptor(target, key);
            if (descriptor is not null && (descriptor.Value.Configurable == false || !ObjectOperations.IsExtensible(target)))
                throw InvalidTrap(operation, $"hid an existing property '{key}'");
        }

        /// <summary>Enumerates keys in trap order, checking that the target's fixed properties are represented.</summary>
        internal IEnumerable<IValue> OwnKeys(bool includeHidden = false)
        {
            IFunction? trap = Trap("ownKeys", out IValue current, out IValue trapHandler);
            if (trap is null) return Reflection.OwnKeys(current, includeHidden);
            IValue collection = trap.Call(trapHandler, [current]);
            if (!PropertyAccess.IsObject(collection)) throw InvalidTrap("ownKeys", "must return an object");
            IValue[] result = Arguments.FromArrayLike(collection);
            HashSet<IValue> keys = [];
            foreach (IValue key in result)
            {
                if (key is not (StringValue or SymbolValue)) throw InvalidTrap("ownKeys", "returned a key that is not a string or symbol");
                if (!keys.Add(key)) throw InvalidTrap("ownKeys", "returned duplicate keys");
            }
            bool extensible = ObjectOperations.IsExtensible(current);
            IValue[] targets = Reflection.OwnKeys(current, includeHidden: true).ToArray();
            IValue[] fixedKeys = targets.Where(key => ObjectOperations.GetOwnDescriptor(current, key)?.Configurable == false).ToArray();
            foreach (IValue key in extensible ? fixedKeys : targets)
                if (!keys.Contains(key))
                    throw InvalidTrap("ownKeys", $"omitted '{key}'");
            if (!extensible && targets.Length != result.Length)
                throw InvalidTrap("ownKeys", "returned extra keys for a non-extensible target");
            return result;
        }

        /// <summary>The own enumerable properties, as <c>Object.entries</c> and spread see them: each key read through <c>get</c>.</summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties =>
            OwnKeys().ToArray().Select(key => new KeyValuePair<IValue, IValue>(key, this[key]));

        /// <summary>The prototype, for <c>instanceof</c> and <c>Object.getPrototypeOf</c>.</summary>
        internal IValue Prototype
        {
            get
            {
                IFunction? trap = Trap("getPrototypeOf", out IValue current, out IValue trapHandler);
                if (trap is null) return PropertyAccess.PrototypeOf(current);
                IValue result = trap.Call(trapHandler, [current]);
                if (!PropertyAccess.IsObject(result) && result is not NullValue)
                    throw InvalidTrap("getPrototypeOf", "must return an object or null");
                if (!ObjectOperations.IsExtensible(current) && !Operations.SameValue(result, ActualPrototype(current)))
                    throw InvalidTrap("getPrototypeOf", "returned a different prototype for a non-extensible target");
                return result;
            }
        }

        /// <summary><c>Object.setPrototypeOf(proxy, prototype)</c>: whether the prototype was set.</summary>
        internal bool SetPrototype(IValue prototype)
        {
            IFunction? trap = Trap("setPrototypeOf", out IValue current, out IValue trapHandler);
            if (trap is null) return ObjectOperations.SetPrototype(current, prototype, throwing: false);
            if (!trap.Call(trapHandler, [current, prototype]).AsBool()) return false;
            if (!ObjectOperations.IsExtensible(current) && !Operations.SameValue(prototype, ActualPrototype(current)))
                throw InvalidTrap("setPrototypeOf", "reported a different prototype for a non-extensible target");
            return true;
        }

        private static IValue ActualPrototype(IValue target) =>
            PropertyAccess.PrototypeOf(target) is IValue prototype and not UndefinedValue ? prototype : NullValue.Instance;

        private static ScriptException InvalidTrap(string trap, string reason) =>
            new(new ErrorValue("TypeError", $"'{trap}' on proxy: trap {reason}"));

        /// <summary><c>Object.getOwnPropertyDescriptor(proxy, key)</c>: a descriptor object, or <c>undefined</c>.</summary>
        internal PropertyDescriptor? GetOwnPropertyDescriptor(IValue key)
        {
            IFunction? trap = Trap("getOwnPropertyDescriptor", out IValue current, out IValue trapHandler);
            if (trap is null) return ObjectOperations.GetOwnDescriptor(current, key);
            IValue result = trap.Call(trapHandler, [current, key]);
            if (result is not UndefinedValue && !PropertyAccess.IsObject(result))
                throw InvalidTrap("getOwnPropertyDescriptor", "must return an object or undefined");
            PropertyDescriptor? actual = ObjectOperations.GetOwnDescriptor(current, key);
            if (result is UndefinedValue)
            {
                if (actual is not null && (actual.Value.Configurable == false || !ObjectOperations.IsExtensible(current)))
                    throw InvalidTrap("getOwnPropertyDescriptor", $"hid '{key}'");
                return null;
            }

            bool extensible = ObjectOperations.IsExtensible(current);
            PropertyDescriptor descriptor = PropertyDescriptor.FromObject(result).Complete();
            ValidateReportedDescriptor("getOwnPropertyDescriptor", descriptor, actual, extensible, key);
            return descriptor;
        }

        /// <summary><c>Object.defineProperty(proxy, key, descriptor)</c>: whether the property was defined.</summary>
        internal bool DefineProperty(IValue key, PropertyDescriptor descriptor)
        {
            IFunction? trap = Trap("defineProperty", out IValue current, out IValue trapHandler);
            if (trap is null) return ObjectOperations.Define(current, key, descriptor, throwing: false);
            if (!trap.Call(trapHandler, [current, key, descriptor.ToObject()]).AsBool()) return false;
            PropertyDescriptor? actual = ObjectOperations.GetOwnDescriptor(current, key);
            ValidateReportedDescriptor("defineProperty", descriptor, actual, ObjectOperations.IsExtensible(current), key);
            return true;
        }

        private static void ValidateReportedDescriptor(string trap, PropertyDescriptor descriptor, PropertyDescriptor? actual,
            bool extensible, IValue key)
        {
            if (!descriptor.IsCompatible(extensible, actual) ||
                descriptor.Configurable == false && actual?.Configurable != false ||
                actual is { Configurable: false, Writable: true } && descriptor.Writable == false)
                throw InvalidTrap(trap, $"reported an incompatible descriptor for '{key}'");
        }

        /// <summary>
        /// <c>Object.isExtensible(proxy)</c>. As in JavaScript, the trap must agree with the target, since a proxy
        /// can't claim a frozen object can be added to, or the reverse.
        /// </summary>
        internal bool IsExtensible()
        {
            if (Trap("isExtensible", out IValue current, out IValue trapHandler) is not IFunction trap)
                return ObjectOperations.IsExtensible(current);
            bool result = trap.Call(trapHandler, [current]).AsBool();
            if (result != ObjectOperations.IsExtensible(current))
                throw new ScriptException(new ErrorValue("TypeError", $"'isExtensible' on proxy: trap result does not reflect extensibility of proxy target (which is '{(!result).ToString().ToLowerInvariant()}')"));
            return result;
        }

        /// <summary>
        /// <c>Object.preventExtensions(proxy)</c>: whether the proxy is now not extensible. A trap that says so must
        /// have made the target so, as in JavaScript.
        /// </summary>
        internal bool PreventExtensions()
        {
            if (Trap("preventExtensions", out IValue current, out IValue trapHandler) is not IFunction trap)
                return ObjectOperations.PreventExtensions(current);
            bool result = trap.Call(trapHandler, [current]).AsBool();
            if (result && ObjectOperations.IsExtensible(current))
                throw new ScriptException(new ErrorValue("TypeError", "'preventExtensions' on proxy: trap returned truish but the proxy target is extensible"));
            return result;
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        /// <summary>Prints as its target does, as Node shows a proxy.</summary>
        public override string ToString() => target?.ToString() ?? "Proxy {<revoked>}";
    }

    /// <summary>A proxy for a function: calls go to the <c>apply</c> trap and <c>new</c> to the <c>construct</c> trap.</summary>
    public sealed class FunctionProxyValue : ProxyValue, IConstructor
    {
        public FunctionProxyValue(IFunction target, ObjectValue handler) : this(target, (IValue)handler) { }

        internal FunctionProxyValue(IFunction target, IValue handler) : base(target, handler) =>
            IsConstructible = CallOperations.IsConstructor(target);

        internal bool IsConstructible { get; }

        internal FunctionInvocation PrepareCall(IValue thisValue, IEnumerable<IValue> arguments)
        {
            IValue[] values = arguments.ToArray();
            return Trap("apply", out IValue current, out IValue trapHandler) is IFunction trap
                ? new(trap, trapHandler, [current, thisValue, new ListValue(values)])
                : new((IFunction)current, thisValue, values);
        }

        public IValue Call(IValue thisValue, IEnumerable<IValue> arguments) => PrepareCall(thisValue, arguments).Call();

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            if (Realm.Current.IsStandards)
            {
                CallOperations.RequireConstructor(this);
                IFunction? construct = Trap("construct", out IValue target, out IValue trapHandler);
                IFunction current = (IFunction)target;
                if (construct is null) return CallOperations.Construct(current, arguments, newTarget);
                IValue result = construct.Call(trapHandler, [current, new ListValue(arguments), newTarget]);
                return PropertyAccess.IsObject(result)
                    ? result
                    : throw new ScriptException(new ErrorValue("TypeError", "The proxy's 'construct' trap must return an object"));
            }
            if (Trap("construct") is IFunction trap)
            {
                IValue result = CallTrap(trap, Target, new ListValue(arguments.ToList()), ReferenceEquals(newTarget, this) ? Target : newTarget);
                return PropertyAccess.IsObject(result)
                    ? result
                    : throw new ScriptException(new ErrorValue("TypeError", "The proxy's 'construct' trap must return an object"));
            }
            return Target is IConstructor constructor
                ? constructor.Construct(arguments, ReferenceEquals(newTarget, this) ? constructor : newTarget)
                : ((IFunction)Target).Call(UndefinedValue.Instance, arguments);
        }
    }

    /// <summary>Operations on any object's own properties, shared by <c>Reflect</c>, proxies and <c>Object</c>.</summary>
    internal static class Reflection
    {
        /// <summary>
        /// A value's own keys: an object's, a function's, a list's indexes and <c>length</c>, a module namespace's exports.
        /// With <paramref name="includeHidden"/>, non-enumerable keys and symbols too, as <c>Reflect.ownKeys</c> gives them.
        /// </summary>
        public static IEnumerable<IValue> OwnKeys(IValue value, bool includeHidden) => value switch
        {
            ObjectValue obj => includeHidden ? obj.AllOwnKeys.Select(key => key.Key).ToArray() : obj.OwnKeys.Where(key => key is not SymbolValue).ToArray(),
            FunctionValue function => OwnKeys(function.OwnPropertyStore, includeHidden),
            Builtins.BoundFunction { OwnPropertyStore: { } store } => OwnKeys(store, includeHidden),
            GeneratorValue { OwnPropertyStore: { } store } => OwnKeys(store, includeHidden),
            AsyncGeneratorValue { OwnPropertyStore: { } store } => OwnKeys(store, includeHidden),
            PromiseValue { OwnPropertyStore: { } store } => OwnKeys(store, includeHidden),
            IteratorValue { OwnPropertyStore: { } store } => OwnKeys(store, includeHidden),
            NativeFunction function when Realm.Current.IsStandards => OwnKeys(Realm.Current.NativeProperties(function), includeHidden),
            NamespaceValue ns when Realm.Current.IsStandards => OwnKeys(Realm.Current.NamespaceProperties(ns), includeHidden),
            DateValue date when Realm.Current.IsStandards => OwnKeys(date.OwnPropertyStore, includeHidden),
            RegexValue regex when Realm.Current.IsStandards => OwnKeys(regex.OwnPropertyStore, includeHidden),
            ProxyValue proxy => proxy.OwnKeys(includeHidden),
            ListValue { IsExotic: true } list => list.ArrayOwnKeys(includeHidden).ToArray(),
            Builtins.TypedArrayValue { IsExotic: true } typed => typed.OwnKeys(includeHidden).ToArray(),
            ListValue list => list.OwnIndices.Select(i => (IValue)new StringValue(i.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .Concat(includeHidden ? new IValue[] { new StringValue("length") } : Array.Empty<IValue>()).ToArray(),
            ModuleNamespaceValue { IsStandard: true } module when includeHidden => module.Keys.Append(SymbolValue.ToStringTag),
            ModuleNamespaceValue module => module.Keys,
            ErrorValue { IsStandard: true } error => OwnKeys(error.OwnPropertyStore, includeHidden),
            ErrorValue error => error.OwnProperties.Select(property => property.Key).ToArray(),
            _ => Array.Empty<IValue>(),
        };
    }
}

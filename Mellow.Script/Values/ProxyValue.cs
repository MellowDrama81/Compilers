using Mellow.Script.Operators;

namespace Mellow.Script.Values
{
    /// <summary>
    /// A proxy, made by <c>new Proxy(target, handler)</c>: it behaves like <c>target</c>, except that each operation the
    /// handler has a trap for calls the trap instead. The traps supported are <c>get</c>, <c>set</c>, <c>has</c>
    /// (<c>in</c>), <c>deleteProperty</c>, <c>ownKeys</c> (<c>Object.keys</c>, <c>for…in</c>, spread),
    /// <c>getPrototypeOf</c> (<c>instanceof</c>), and, for a function target, <c>apply</c> and <c>construct</c>.
    /// </summary>
    public class ProxyValue : IValue
    {
        public ProxyValue(IValue target, ObjectValue handler)
        {
            this.target = target;
            this.handler = handler;
        }

        private IValue? target;
        private ObjectValue? handler;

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
        protected IFunction? Trap(string name)
        {
            ObjectValue current = handler ?? throw Revoked(name);
            IValue trap = current[new StringValue(name)];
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
            get => Trap("get") is IFunction trap ? CallTrap(trap, Target, key, this) : Target[key];
            set
            {
                if (Trap("set") is IFunction trap)
                {
                    if (!CallTrap(trap, Target, key, value, this).AsBool())
                        throw new ScriptException(new ErrorValue("TypeError", $"'set' on proxy: trap returned falsish for property '{ValueFormatter.FormatKey(key)}'"));
                    return;
                }
                Target[key] = value;
            }
        }

        /// <summary><c>key in proxy</c>.</summary>
        internal bool Has(IValue key) => Trap("has") is IFunction trap ? CallTrap(trap, Target, key).AsBool() : Operations.In(key, Target);

        /// <summary><c>delete proxy[key]</c>.</summary>
        internal bool Delete(IValue key)
        {
            if (Trap("deleteProperty") is not IFunction trap) return Operations.Delete(Target, key);
            if (!CallTrap(trap, Target, key).AsBool())
                throw new ScriptException(new ErrorValue("TypeError", $"'deleteProperty' on proxy: trap returned falsish for property '{ValueFormatter.FormatKey(key)}'"));
            return true;
        }

        /// <summary>The own keys, as the <c>ownKeys</c> trap gives them, or the target's enumerable ones.</summary>
        internal IEnumerable<IValue> OwnKeys()
        {
            if (Trap("ownKeys") is IFunction trap)
                return Iteration.Values(CallTrap(trap, Target), "The result of the ownKeys trap", "used as keys").ToArray();
            return Reflection.OwnKeys(Target, includeHidden: false);
        }

        /// <summary>The own enumerable properties, as <c>Object.entries</c> and spread see them: each key read through <c>get</c>.</summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties =>
            OwnKeys().ToArray().Select(key => new KeyValuePair<IValue, IValue>(key, this[key]));

        /// <summary>The prototype, for <c>instanceof</c> and <c>Object.getPrototypeOf</c>.</summary>
        internal IValue Prototype => Trap("getPrototypeOf") is IFunction trap ? CallTrap(trap, Target) : PropertyAccess.PrototypeOf(Target);

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        /// <summary>Prints as its target does, as Node shows a proxy.</summary>
        public override string ToString() => target?.ToString() ?? "Proxy {<revoked>}";
    }

    /// <summary>A proxy for a function: calls go to the <c>apply</c> trap and <c>new</c> to the <c>construct</c> trap.</summary>
    public sealed class FunctionProxyValue : ProxyValue, IConstructor
    {
        public FunctionProxyValue(IFunction target, ObjectValue handler) : base(target, handler) { }

        public IValue Call(IValue thisValue, IEnumerable<IValue> arguments)
        {
            IValue[] values = arguments.ToArray();
            return Trap("apply") is IFunction trap
                ? CallTrap(trap, Target, thisValue, new ListValue(values.ToList()))
                : ((IFunction)Target).Call(thisValue, values);
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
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
            ProxyValue proxy => proxy.OwnKeys(),
            ListValue list => Enumerable.Range(0, list.Items.Count).Select(i => (IValue)new StringValue(i.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .Concat(includeHidden ? new IValue[] { new StringValue("length") } : Array.Empty<IValue>()).ToArray(),
            ModuleNamespaceValue module => module.OwnProperties.Select(property => property.Key).ToArray(),
            ErrorValue error => error.OwnProperties.Select(property => property.Key).ToArray(),
            _ => Array.Empty<IValue>(),
        };
    }
}

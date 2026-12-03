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
            _ => null,
        };

        /// <summary><c>getOwnPropertyDescriptor</c>: the descriptor, or <c>undefined</c> if there's no such own property.</summary>
        public static IValue Describe(IValue value, IValue key) => value switch
        {
            ProxyValue proxy => proxy.GetOwnPropertyDescriptor(key),
            ListValue list => list.DescribeProperty(key),
            _ => Store(value)?.DescribeProperty(key) ?? UndefinedValue.Instance,
        };

        /// <summary><c>defineProperty</c>. An ordinary object throws its own <c>TypeError</c> when the definition isn't allowed.</summary>
        public static bool Define(IValue value, IValue key, IValue descriptor)
        {
            switch (value)
            {
                case ProxyValue proxy:
                    return proxy.DefineProperty(key, descriptor);
                default:
                    ObjectValue store = Store(value) ?? throw new ScriptException(new ErrorValue("TypeError", "Object.defineProperty called on non-object"));
                    store.DefineProperty(key, descriptor);
                    return true;
            }
        }

        /// <summary>
        /// <c>setPrototypeOf</c>: false if the object isn't extensible or the change would make a cycle. With
        /// <paramref name="throwing"/>, those are <c>TypeError</c>s instead, with JavaScript's messages.
        /// </summary>
        public static bool SetPrototype(IValue value, IValue prototype, bool throwing)
        {
            if (value is ProxyValue proxy) return proxy.SetPrototype(prototype);
            if (value is not ObjectValue target) return true;
            for (IValue current = prototype; current is ObjectValue ancestor; current = ancestor.Prototype)
                if (ReferenceEquals(ancestor, target))
                    return throwing ? throw new ScriptException(new ErrorValue("TypeError", "Cyclic __proto__ value")) : false;
            IValue normalised = prototype is NullValue ? UndefinedValue.Instance : prototype;
            if (!target.IsExtensible && !ReferenceEquals(target.Prototype, normalised) && !(target.Prototype is UndefinedValue && normalised is UndefinedValue))
                return throwing ? throw new ScriptException(new ErrorValue("TypeError", "Cannot set the prototype of an object that isn't extensible")) : false;
            target.Prototype = normalised;
            return true;
        }

        /// <summary><c>isExtensible</c>: whether properties can be added. Values that aren't objects can't have any.</summary>
        public static bool IsExtensible(IValue value) => value switch
        {
            ProxyValue proxy => proxy.IsExtensible(),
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
                default:
                    Store(value)?.PreventExtensions();
                    return true;
            }
        }
    }
}

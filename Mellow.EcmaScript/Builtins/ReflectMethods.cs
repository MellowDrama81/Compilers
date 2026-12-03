using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// <c>Reflect</c>, the object operations as functions, and the <c>Proxy</c> constructor, as in JavaScript.
    /// </summary>
    internal static class ReflectMethods
    {
        public static NamespaceValue Reflect { get; } = new NamespaceValue("Reflect", new[]
        {
            Member("get", args => Arguments.Get(args, 2) is UndefinedValue
                ? Object(args, "get")[Arguments.Get(args, 1)]
                : PropertyAccess.Get(Object(args, "get"), Arguments.Get(args, 1), Arguments.Get(args, 2))),
            Member("set", args =>
            {
                IValue target = Object(args, "set");
                try
                {
                    target[Arguments.Get(args, 1)] = Arguments.Get(args, 2);
                    return BooleanValue.True;
                }
                catch (ScriptException exception) when (exception.Value is ErrorValue { Name: "TypeError" })
                {
                    // Reflect.set reports a read-only or non-extensible failure as false, rather than throwing.
                    return BooleanValue.False;
                }
            }),
            Member("has", args => BooleanValue.From(Operations.In(Arguments.Get(args, 1), Object(args, "has")))),
            Member("deleteProperty", args =>
            {
                try
                {
                    return BooleanValue.From(Operations.Delete(Object(args, "deleteProperty"), Arguments.Get(args, 1)));
                }
                catch (ScriptException exception) when (exception.Value is ErrorValue { Name: "TypeError" })
                {
                    return BooleanValue.False;
                }
            }),
            Member("ownKeys", args => new ListValue(Reflection.OwnKeys(Object(args, "ownKeys"), includeHidden: true).ToList())),
            Member("getPrototypeOf", args =>
            {
                IValue prototype = PropertyAccess.PrototypeOf(Object(args, "getPrototypeOf"));
                return prototype is UndefinedValue ? NullValue.Instance : prototype;
            }),
            Member("setPrototypeOf", args =>
            {
                IValue target = Object(args, "setPrototypeOf");
                IValue prototype = Arguments.Get(args, 1);
                if (prototype is not (ObjectValue or NullValue or ProxyValue))
                    throw new ScriptException(new ErrorValue("TypeError", $"Object prototype may only be an Object or null: {ValueFormatter.FormatNested(prototype)}"));
                return BooleanValue.From(ObjectOperations.SetPrototype(target, prototype, throwing: false));
            }),
            Member("defineProperty", args =>
            {
                IValue target = Object(args, "defineProperty");
                if (target is not ProxyValue && ObjectOperations.Store(target) is null) return BooleanValue.False;
                try
                {
                    return BooleanValue.From(ObjectOperations.Define(target, Arguments.Get(args, 1), Arguments.Get(args, 2)));
                }
                catch (ScriptException exception) when (exception.Value is ErrorValue { Name: "TypeError" })
                {
                    return BooleanValue.False;
                }
            }),
            Member("getOwnPropertyDescriptor", args => ObjectOperations.Describe(Object(args, "getOwnPropertyDescriptor"), Arguments.Get(args, 1))),
            Member("isExtensible", args => BooleanValue.From(ObjectOperations.IsExtensible(Object(args, "isExtensible")))),
            Member("preventExtensions", args => BooleanValue.From(ObjectOperations.PreventExtensions(Object(args, "preventExtensions")))),
            Member("apply", args =>
            {
                IFunction function = Arguments.Get(args, 0) as IFunction
                    ?? throw new ScriptException(new ErrorValue("TypeError", "Reflect.apply expects a function"));
                return function.Call(Arguments.Get(args, 1), Iteration.Values(Arguments.Get(args, 2), "Reflect.apply's arguments", "used as arguments").ToArray());
            }),
            Member("construct", args =>
            {
                IValue[] arguments = Iteration.Values(Arguments.Get(args, 1), "Reflect.construct's arguments", "used as arguments").ToArray();
                IFunction newTarget = Arguments.IsMissing(args, 2) ? Arguments.Get(args, 0) as IFunction ?? NotConstructor(args) : Arguments.Get(args, 2) as IFunction ?? NotConstructor(args);
                return Arguments.Get(args, 0) switch
                {
                    IConstructor constructor => constructor.Construct(arguments, newTarget),
                    NativeFunction native => native.Call(UndefinedValue.Instance, arguments),
                    _ => NotConstructor(args),
                };
            }),
        });

        /// <summary>
        /// <c>new Proxy(target, handler)</c>, and <c>Proxy.revocable(target, handler)</c>, which gives
        /// <c>{proxy, revoke}</c>. A proxy needs <c>new</c>, as in JavaScript.
        /// </summary>
        public static NativeFunction Proxy { get; } = new ProxyConstructor();

        private sealed class ProxyConstructor : NativeFunction, IConstructor
        {
            public ProxyConstructor()
                : base("Proxy", (thisValue, args) => throw new ScriptException(new ErrorValue("TypeError", "Constructor Proxy requires 'new'")), new[]
                {
                    Member("revocable", args =>
                    {
                        ProxyValue proxy = Create(args);
                        ObjectValue result = Realm.NewObject();
                        result[new StringValue("proxy")] = proxy;
                        result[new StringValue("revoke")] = new NativeFunction("revoke", (thisValue, revokeArgs) => { proxy.Revoke(); return UndefinedValue.Instance; });
                        return result;
                    }),
                })
            {
                InstanceTest = value => false;
            }

            public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget) => Create(arguments);

            private static ProxyValue Create(IReadOnlyList<IValue> args)
            {
                IValue target = Arguments.Get(args, 0);
                if (!PropertyAccess.IsObject(target) || Arguments.Get(args, 1) is not ObjectValue handler)
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot create proxy with a non-object as target or handler"));
                return target is IFunction function ? new FunctionProxyValue(function, handler) : new ProxyValue(target, handler);
            }
        }

        private static IValue Object(IReadOnlyList<IValue> args, string method)
        {
            IValue target = Arguments.Get(args, 0);
            return PropertyAccess.IsObject(target)
                ? target
                : throw new ScriptException(new ErrorValue("TypeError", $"Reflect.{method} called on non-object"));
        }

        private static IFunction NotConstructor(IReadOnlyList<IValue> args) =>
            throw new ScriptException(new ErrorValue("TypeError", $"{ValueFormatter.FormatNested(Arguments.Get(args, 0))} is not a constructor"));

        private static KeyValuePair<string, IValue> Member(string name, Func<IReadOnlyList<IValue>, IValue> implementation) =>
            new KeyValuePair<string, IValue>(name, new NativeFunction(name, (thisValue, args) => implementation(args)));
    }
}

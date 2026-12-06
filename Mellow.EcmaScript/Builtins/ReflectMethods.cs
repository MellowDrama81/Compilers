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
            Member("get", args =>
            {
                IValue target = Object(args, "get");
                IValue key = Key(args);
                return PropertyAccess.Get(target, key, args.Count < 3 ? target : args[2]);
            }),
            Member("set", args =>
            {
                IValue target = Object(args, "set");
                if (Realm.Current.IsStandards)
                    return BooleanValue.From(ObjectOperations.Set(target, Key(args), Arguments.Get(args, 2), args.Count < 4 ? target : args[3]));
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
            Member("has", args =>
            {
                IValue target = Object(args, "has");
                return BooleanValue.From(Operations.In(Key(args), target));
            }),
            Member("deleteProperty", args =>
            {
                IValue target = Object(args, "deleteProperty");
                if (Realm.Current.IsStandards)
                    return BooleanValue.From(ObjectOperations.Delete(target, Key(args)));
                try
                {
                    return BooleanValue.From(Operations.Delete(target, Arguments.Get(args, 1)));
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
                if (prototype is not NullValue && !PropertyAccess.IsObject(prototype))
                    throw new ScriptException(new ErrorValue("TypeError", $"Object prototype may only be an Object or null: {ValueFormatter.FormatNested(prototype)}"));
                return BooleanValue.From(ObjectOperations.SetPrototype(target, prototype, throwing: false));
            }),
            Member("defineProperty", args =>
            {
                IValue target = Object(args, "defineProperty");
                if (target is not (ProxyValue or ListValue { IsExotic: true } or ModuleNamespaceValue { IsStandard: true }) &&
                    ObjectOperations.Store(target) is null) return BooleanValue.False;
                if (Realm.Current.IsStandards)
                    return BooleanValue.From(ObjectOperations.Define(target, Key(args), Arguments.Get(args, 2), throwing: false));
                try
                {
                    return BooleanValue.From(ObjectOperations.Define(target, Arguments.Get(args, 1), Arguments.Get(args, 2)));
                }
                catch (ScriptException exception) when (exception.Value is ErrorValue { Name: "TypeError" })
                {
                    return BooleanValue.False;
                }
            }),
            Member("getOwnPropertyDescriptor", args => ObjectOperations.Describe(Object(args, "getOwnPropertyDescriptor"), Key(args))),
            Member("isExtensible", args => BooleanValue.From(ObjectOperations.IsExtensible(Object(args, "isExtensible")))),
            Member("preventExtensions", args => BooleanValue.From(ObjectOperations.PreventExtensions(Object(args, "preventExtensions")))),
            Member("apply", args =>
            {
                IFunction function = Arguments.Get(args, 0) as IFunction
                    ?? throw new ScriptException(new ErrorValue("TypeError", "Reflect.apply expects a function"));
                if (Realm.Current.IsStandards)
                    return function.Call(Arguments.Get(args, 1), Arguments.FromArrayLike(Arguments.Get(args, 2)));
                return function.Call(Arguments.Get(args, 1), Iteration.Values(Arguments.Get(args, 2), "Reflect.apply's arguments", "used as arguments").ToArray());
            }),
            Member("construct", args =>
            {
                if (Realm.Current.IsStandards)
                {
                    IFunction target = CallOperations.RequireConstructor(Arguments.Get(args, 0));
                    IFunction effectiveNewTarget = args.Count < 3 ? target : CallOperations.RequireConstructor(args[2]);
                    return CallOperations.Construct(target, Arguments.FromArrayLike(Arguments.Get(args, 1)), effectiveNewTarget);
                }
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

        private static IValue Key(IReadOnlyList<IValue> args) => Realm.Current.IsStandards
            ? ObjectOperations.ToPropertyKey(Arguments.Get(args, 1))
            : Arguments.Get(args, 1);

        /// <summary>
        /// <c>new Proxy(target, handler)</c>, and <c>Proxy.revocable(target, handler)</c>, which gives
        /// <c>{proxy, revoke}</c>. A proxy needs <c>new</c>, as in JavaScript.
        /// </summary>
        public static NativeFunction Proxy { get; } = new ProxyConstructor();

        internal static NativeFunction CreateProxyConstructor(Realm realm) => new ProxyConstructor(realm);

        private sealed class ProxyConstructor : NativeFunction, IConstructor
        {
            public ProxyConstructor(Realm? realm = null)
                : base("Proxy", (_, _) =>
                {
                    using IDisposable? scope = realm?.Enter();
                    throw new ScriptException(new ErrorValue("TypeError", "Constructor Proxy requires 'new'"));
                }, [Revocable(realm)])
            {
                FunctionRealm = realm;
                InstanceTest = value => false;
                Arity = 2;
            }

            public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
            {
                using IDisposable? scope = FunctionRealm?.Enter();
                return Create(arguments);
            }

            private static KeyValuePair<string, IValue> Revocable(Realm? realm)
            {
                NativeFunction method = new("revocable", (_, args) =>
                {
                    ProxyValue proxy = Create(args);
                    ObjectValue result = Realm.NewObject();
                    result[new StringValue("proxy")] = proxy;
                    result[new StringValue("revoke")] = new NativeFunction(Realm.Current.IsStandards ? "" : "revoke",
                        (_, _) => { proxy.Revoke(); return UndefinedValue.Instance; }) { FunctionRealm = realm };
                    return result;
                }) { Arity = 2 };
                return new("revocable", realm is null ? method : method.InRealm(realm));
            }

            private static ProxyValue Create(IReadOnlyList<IValue> args)
            {
                IValue target = Arguments.Get(args, 0);
                IValue handler = Arguments.Get(args, 1);
                if (!PropertyAccess.IsObject(target) || !PropertyAccess.IsObject(handler))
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
            new(name, new NativeFunction(name, (_, args) => implementation(args))
            {
                Arity = name switch
                {
                    "apply" or "defineProperty" or "set" => 3,
                    "construct" or "deleteProperty" or "get" or "getOwnPropertyDescriptor" or "has" or "revocable" or "setPrototypeOf" => 2,
                    _ => 1,
                },
            });
    }
}

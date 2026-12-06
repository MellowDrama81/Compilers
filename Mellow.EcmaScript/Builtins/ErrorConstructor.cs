using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// <c>Error(message?, options?)</c> and its subtypes, called with or without <c>new</c>. <c>options.cause</c>, if
    /// given, becomes the error's <c>cause</c>. A class can extend one (<c>class NotFound extends Error</c>): its
    /// objects are errors, with the class's methods and getters.
    /// </summary>
    internal sealed class ErrorConstructor : NativeFunction, IConstructor
    {
        public ErrorConstructor(string name, Realm? realm = null) : this(name, realm, new ObjectValue(UndefinedValue.Instance)) { }

        private ErrorConstructor(string name, Realm? realm, ObjectValue prototype)
            : base(name, (thisValue, args) => CreateInRealm(name, args, realm), Members(name, realm))
        {
            prototype.DefineOwn(new StringValue("constructor"), this, enumerable: false);
            FunctionRealm = realm;
            PrototypeObject = () => realm?.ErrorPrototype(Name) ?? prototype;
            InstanceTest = value => value is ErrorValue error && (name == "Error" || error.Type == name);
            Arity = name == "AggregateError" ? 2 : 1;
        }

        private static IEnumerable<KeyValuePair<string, IValue>> Members(string name, Realm? realm)
        {
            if (name != "Error" || realm is null) yield break;
            NativeFunction isError = new("isError", (_, args) => BooleanValue.From(Arguments.Get(args, 0) is ErrorValue)) { Arity = 1 };
            yield return new("isError", isError.InRealm(realm));
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            using IDisposable? scope = FunctionRealm?.Enter();
            // OrdinaryCreateFromConstructor reads newTarget.prototype before the message is converted.
            IValue? standardsPrototype = null;
            if (!ReferenceEquals(newTarget, this) && Realm.Current.IsStandards)
            {
                IValue prototype = newTarget[new StringValue("prototype")];
                standardsPrototype = PropertyAccess.IsObject(prototype)
                    ? prototype : CallOperations.RealmOf(newTarget).ErrorPrototype(Name);
            }
            ErrorValue error = Create(Name, arguments);
            if (standardsPrototype is not null) error.OwnPropertyStore.Prototype = standardsPrototype;
            else if (!ReferenceEquals(newTarget, this)) error.Prototype = FunctionValue.PrototypeFor(newTarget);
            return error;
        }

        private static IValue CreateInRealm(string name, IReadOnlyList<IValue> args, Realm? realm)
        {
            using IDisposable? scope = realm?.Enter();
            return Create(name, args);
        }

        private static ErrorValue Create(string name, IReadOnlyList<IValue> args)
        {
            int offset = name == "AggregateError" ? 1 : 0;
            IValue message = Arguments.Get(args, offset);
            string? text = message is UndefinedValue ? null : message.AsString();
            IValue options = Arguments.Get(args, offset + 1);
            StringValue key = new("cause");
            bool hasCause = Realm.Current.IsStandards ? PropertyAccess.IsObject(options) && Operations.In(key, options)
                : options is ObjectValue obj && obj.HasOwn(key);
            IValue? cause = hasCause ? PropertyAccess.Get(options, key, options) : null;
            if (!Realm.Current.IsStandards && cause is UndefinedValue) cause = null;
            ErrorValue error = new(name, text, cause);
            if (offset != 0)
            {
                ListValue errors = new(Iteration.Values(Arguments.Get(args, 0), "AggregateError errors"));
                ObjectOperations.Define(error, new StringValue("errors"), new PropertyDescriptor(false, true, errors, true));
            }
            return error;
        }
    }
}

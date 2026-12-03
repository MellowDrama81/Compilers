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
        public ErrorConstructor(string name) : this(name, new ObjectValue(UndefinedValue.Instance)) { }

        private ErrorConstructor(string name, ObjectValue prototype)
            : base(name, (thisValue, args) => Create(name, args))
        {
            prototype.DefineOwn(new StringValue("constructor"), this, enumerable: false);
            PrototypeObject = () => Realm.Current.IsStandards ? Realm.Current.ErrorPrototype(Name) : prototype;
            InstanceTest = value => value is ErrorValue error && (name == "Error" || error.Type == name);
            Arity = 1;
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            ErrorValue error = Create(Name, arguments);
            if (!ReferenceEquals(newTarget, this))
            {
                if (Realm.Current.IsStandards)
                {
                    IValue prototype = newTarget[new StringValue("prototype")];
                    if (PropertyAccess.IsObject(prototype)) error.OwnPropertyStore.Prototype = prototype;
                }
                else error.Prototype = FunctionValue.PrototypeFor(newTarget);
            }
            return error;
        }

        private static ErrorValue Create(string name, IReadOnlyList<IValue> args)
        {
            IValue message = Arguments.Get(args, 0);
            string? text = message is UndefinedValue ? null : message.AsString();
            IValue options = Arguments.Get(args, 1);
            StringValue key = new("cause");
            bool hasCause = Realm.Current.IsStandards ? PropertyAccess.IsObject(options) && Operations.In(key, options)
                : options is ObjectValue obj && obj.HasOwn(key);
            IValue? cause = hasCause ? PropertyAccess.Get(options, key, options) : null;
            if (!Realm.Current.IsStandards && cause is UndefinedValue) cause = null;
            return new ErrorValue(name, text, cause);
        }
    }
}

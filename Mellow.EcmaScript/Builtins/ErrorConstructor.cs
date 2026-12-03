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
            : base(name, (thisValue, args) => Create(name, args), new[] { new KeyValuePair<string, IValue>("prototype", prototype) })
        {
            prototype.DefineOwn(new StringValue("constructor"), this, enumerable: false);
            InstanceTest = value => value is ErrorValue error && (name == "Error" || error.Type == name);
        }

        public IValue Construct(IReadOnlyList<IValue> arguments, IFunction newTarget)
        {
            ErrorValue error = Create(Name, arguments);
            if (!ReferenceEquals(newTarget, this)) error.Prototype = FunctionValue.PrototypeFor(newTarget);
            return error;
        }

        private static ErrorValue Create(string name, IReadOnlyList<IValue> args)
        {
            IValue message = Arguments.Get(args, 0);
            IValue cause = Arguments.Get(args, 1) is ObjectValue options && options.HasOwn(new StringValue("cause"))
                ? options[new StringValue("cause")]
                : UndefinedValue.Instance;
            return new ErrorValue(name, message is UndefinedValue ? null : message.AsString(), cause is UndefinedValue ? null : cause);
        }
    }
}

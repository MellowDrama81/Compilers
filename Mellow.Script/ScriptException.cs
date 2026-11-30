using Mellow.Script.Values;

namespace Mellow.Script
{
    /// <summary>
    /// A value thrown by a script's <c>throw</c> statement. If the script doesn't catch it, it reaches the host as this
    /// exception, with the thrown value in <see cref="Value"/>.
    /// </summary>
    public class ScriptException : Exception
    {
        public ScriptException(IValue value) : base(Describe(value))
        {
            Value = value;
        }

        public IValue Value { get; }

        /// <summary>
        /// The value a <c>catch</c> clause receives for <paramref name="exception"/>: the thrown value for a script
        /// <c>throw</c>, or an error object <c>{name, message}</c> for any other exception, such as a runtime error or
        /// an exception from a .NET method.
        /// </summary>
        public static IValue ToValue(Exception exception)
        {
            if (exception is ScriptException scriptException) return scriptException.Value;

            ObjectValue error = new ObjectValue(UndefinedValue.Instance);
            error[new StringValue("name")] = new StringValue(exception.GetType() == typeof(Exception) ? "Error" : exception.GetType().Name);
            error[new StringValue("message")] = new StringValue(exception.Message);
            return error;
        }

        private static string Describe(IValue value)
        {
            // Errors are usually objects with a message, as in JavaScript.
            if (value is ObjectValue && value[new StringValue("message")] is StringValue message)
                return message.Value;
            return value.ToString() ?? "Script exception";
        }
    }
}

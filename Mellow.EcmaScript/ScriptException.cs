using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript
{
    /// <summary>
    /// A value thrown by a script's <c>throw</c> statement. If the script doesn't catch it, it reaches the host as this
    /// exception, with the thrown value in <see cref="Value"/>. If the value is an error the script caught from .NET and
    /// rethrew, the original .NET exception is the <see cref="Exception.InnerException"/>.
    /// </summary>
    /// <summary>
    /// The <c>ReferenceError</c> for using a name that isn't declared anywhere, which <c>typeof</c> catches: for
    /// <c>typeof x</c>, a name that doesn't exist gives <c>"undefined"</c>.
    /// </summary>
    internal sealed class UndeclaredException : ScriptException
    {
        public UndeclaredException(string name) : base(new ErrorValue("ReferenceError", $"{name} is not defined")) { }
    }

    public class ScriptException : Exception
    {
        public ScriptException(IValue value) : base(Describe(value), (value as ErrorValue)?.HostException)
        {
            Value = value;
        }

        public IValue Value { get; }

        /// <summary>
        /// The script's stack trace when the thrown error was created (see <see cref="ErrorValue.Stack"/>), or <c>null</c>
        /// if what was thrown isn't an error. Unlike <see cref="Exception.StackTrace"/>, it lists script functions and
        /// the lines and columns of their calls.
        /// </summary>
        public string? ScriptStackTrace => (Value as ErrorValue)?.Stack;

        /// <summary>
        /// The value a <c>catch</c> clause receives for <paramref name="exception"/>: the thrown value for a script
        /// <c>throw</c>, or an <see cref="ErrorValue"/> for any other exception, such as a runtime error (named
        /// <c>Error</c>) or an exception from a .NET method (named after its type, e.g. <c>ArgumentOutOfRangeException</c>).
        /// </summary>
        public static IValue ToValue(Exception exception)
        {
            if (exception is ScriptException scriptException) return scriptException.Value;

            string name = exception.GetType() == typeof(Exception) ? "Error" : exception.GetType().Name;
            return new ErrorValue(name, exception.Message, hostException: exception);
        }

        private static string Describe(IValue value)
        {
            // Errors are usually objects with a message, as in JavaScript.
            if (value is ErrorValue error) return string.IsNullOrEmpty(error.Message) ? error.Name : error.Message;
            if (value is ObjectValue && value[new StringValue("message")] is StringValue message)
                return message.Value;
            return value.ToString() ?? "Script exception";
        }
    }
}

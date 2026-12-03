namespace Mellow.EcmaScript.Values
{
    /// <summary>
    /// An error object, as created by <c>Error("message")</c> or its subtypes (<c>TypeError</c> and so on), or by
    /// <c>catch</c> for a runtime or .NET error. It has <c>name</c>, <c>message</c> and an optional <c>cause</c>, and
    /// prints as <c>Error: message</c>.
    /// </summary>
    /// <remarks>
    /// As in JavaScript, <c>name</c>, <c>message</c> and <c>cause</c> aren't enumerable: <c>Object.keys</c> and
    /// <c>JSON.stringify</c> only see properties added to the error, such as <c>e.code = 42</c>.
    /// </remarks>
    public class ErrorValue : IValue
    {
        private static readonly NativeFunction toStringMethod = new NativeFunction("toString", (thisValue, args) =>
            new StringValue((thisValue as ErrorValue ?? throw new Exception("toString called on something that isn't an error")).ToString()));

        private readonly OrderedDictionary<IValue, IValue> properties = new OrderedDictionary<IValue, IValue>();

        public ErrorValue(string name, string? message, IValue? cause = null, Exception? hostException = null)
        {
            Name = name;
            Type = name;
            Message = message;
            Cause = cause;
            HostException = hostException;
            frames = CallStack.Capture();
        }

        /// <summary>The calls in progress when it was created, for <see cref="Stack"/>.</summary>
        private readonly CallStack.Frame[] frames;

        private string? stack;

        /// <summary>
        /// <c>error.stack</c>: <c>Name: message</c>, then a line for each call in progress when the error was created,
        /// innermost first, such as <c>    at load (line 4, column 17)</c>. It can be replaced, as in JavaScript.
        /// </summary>
        public string Stack
        {
            get => stack ??= string.Join("\n", CallStack.Describe(frames).Select(line => "    " + line).Prepend(ToString()));
            set => stack = value;
        }

        public string Name { get; set; }

        /// <summary>Which error constructor made it (<c>TypeError</c> and so on), for <c>instanceof</c>. Unlike <see cref="Name"/>, it doesn't change.</summary>
        public string Type { get; }

        /// <summary>
        /// For an error made by a class that extends <c>Error</c>, that class's prototype, where its methods and getters
        /// are found. Otherwise <c>undefined</c>.
        /// </summary>
        public IValue Prototype { get; internal set; } = UndefinedValue.Instance;

        /// <summary>The message, or null if none was given (it then reads as <c>""</c>).</summary>
        public string? Message { get; set; }

        public IValue? Cause { get; set; }

        /// <summary>The .NET exception this error was caught from, if any, so rethrowing it keeps the original as the inner exception.</summary>
        public Exception? HostException { get; }

        /// <summary>Properties added to the error (not <c>name</c>, <c>message</c> or <c>cause</c>), in the order they were added.</summary>
        internal IEnumerable<KeyValuePair<IValue, IValue>> OwnProperties => properties;

        internal bool HasOwn(IValue key) => key switch
        {
            StringValue { Value: "message" } => Message is not null,
            StringValue { Value: "cause" } => Cause is not null,
            _ => properties.ContainsKey(key),
        };

        public IValue this[IValue key]
        {
            get
            {
                switch (key)
                {
                    case StringValue { Value: "name" }: return new StringValue(Name);
                    case StringValue { Value: "message" }: return new StringValue(Message ?? "");
                    case StringValue { Value: "cause" }: return Cause ?? UndefinedValue.Instance;
                    case StringValue { Value: "stack" }: return new StringValue(Stack);
                }
                if (properties.TryGetValue(key, out IValue? value)) return value;
                if (Prototype is ObjectValue prototype)
                {
                    IValue inherited = prototype.Get(key, this);
                    if (inherited is not UndefinedValue) return inherited;
                }
                return key is StringValue { Value: "toString" } ? toStringMethod : UndefinedValue.Instance;
            }
            set
            {
                switch (key)
                {
                    case StringValue { Value: "name" }: Name = value.ToString() ?? ""; return;
                    case StringValue { Value: "message" }: Message = value is StringValue text ? text.Value : value.ToString(); return;
                    case StringValue { Value: "cause" }: Cause = value is UndefinedValue ? null : value; return;
                    case StringValue { Value: "stack" }: Stack = value.ToString() ?? ""; return;
                }
                if (value is UndefinedValue) properties.Remove(key);
                else properties[key] = value;
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        /// <summary><c>Error: message</c>, or just the name if there's no message, as JavaScript's Error.prototype.toString.</summary>
        public override string ToString() => string.IsNullOrEmpty(Message) ? Name : $"{Name}: {Message}";
    }
}

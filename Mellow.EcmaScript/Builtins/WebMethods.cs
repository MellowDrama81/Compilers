using System.Text;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins
{
    /// <summary>
    /// <c>encodeURIComponent</c>, <c>encodeURI</c>, <c>decodeURIComponent</c> and <c>decodeURI</c>, which escape text as
    /// UTF-8 <c>%XX</c> sequences; and <c>structuredClone</c>, a deep copy.
    /// </summary>
    internal static class WebMethods
    {
        private const string Unreserved = "-_.!~*'()";
        private const string Reserved = ";/?:@&=+$,#";

        public static NativeFunction EncodeURIComponent { get; } = Function("encodeURIComponent", text => Encode(text, Unreserved));
        public static NativeFunction EncodeURI { get; } = Function("encodeURI", text => Encode(text, Unreserved + Reserved));
        public static NativeFunction DecodeURIComponent { get; } = Function("decodeURIComponent", text => Decode(text, ""));
        public static NativeFunction DecodeURI { get; } = Function("decodeURI", text => Decode(text, Reserved));
        public static NativeFunction Escape { get; } = Function("escape", EscapeCodeUnits);
        public static NativeFunction Unescape { get; } = Function("unescape", UnescapeCodeUnits);

        private static NativeFunction Function(string name, Func<string, string> implementation) =>
            new NativeFunction(name, (_, args) => new StringValue(implementation(
                Conversions.ToPrimitive(Arguments.Get(args, 0), PrimitiveHint.String).AsString()))) { Arity = 1 };

        private static string EscapeCodeUnits(string text)
        {
            StringBuilder result = new(text.Length);
            foreach (char unit in text)
            {
                if (char.IsAsciiLetterOrDigit(unit) || "@*_+-./".Contains(unit)) result.Append(unit);
                else result.Append(unit < 256 ? "%" : "%u").Append(((int)unit).ToString(unit < 256 ? "X2" : "X4",
                    System.Globalization.CultureInfo.InvariantCulture));
            }
            return result.ToString();
        }

        private static string UnescapeCodeUnits(string text)
        {
            StringBuilder result = new(text.Length);
            for (int index = 0; index < text.Length; index++)
            {
                if (text[index] == '%' && index + 2 < text.Length)
                {
                    bool wide = text[index + 1] == 'u';
                    int width = wide ? 4 : 2;
                    int start = index + (wide ? 2 : 1);
                    if (start + width <= text.Length && text.AsSpan(start, width).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0 &&
                        ushort.TryParse(text.AsSpan(start, width), System.Globalization.NumberStyles.HexNumber,
                            System.Globalization.CultureInfo.InvariantCulture, out ushort unit))
                    {
                        result.Append((char)unit);
                        index = start + width - 1;
                        continue;
                    }
                }
                result.Append(text[index]);
            }
            return result.ToString();
        }

        private static ScriptException Malformed() => new ScriptException(new ErrorValue("URIError", "URI malformed"));

        /// <summary>Escapes every character but letters, digits and <paramref name="keep"/> as the <c>%XX</c> of its UTF-8 bytes.</summary>
        private static string Encode(string text, string keep)
        {
            StringBuilder result = new StringBuilder(text.Length);
            byte[] bytes = new byte[4];
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 128 && (char.IsAsciiLetterOrDigit(c) || keep.IndexOf(c) >= 0))
                {
                    result.Append(c);
                    continue;
                }

                int codePoint;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) throw Malformed();
                    codePoint = char.ConvertToUtf32(c, text[++i]);
                }
                else if (char.IsLowSurrogate(c)) throw Malformed();
                else codePoint = c;

                int count = Encoding.UTF8.GetBytes(char.ConvertFromUtf32(codePoint), bytes);
                for (int b = 0; b < count; b++) result.Append('%').Append(bytes[b].ToString("X2"));
            }
            return result.ToString();
        }

        /// <summary>
        /// Turns <c>%XX</c> sequences back into the characters their UTF-8 bytes spell, except those for characters in
        /// <paramref name="keepEscaped"/>, which stay as they are. A sequence that isn't valid is a <c>URIError</c>.
        /// </summary>
        private static string Decode(string text, string keepEscaped)
        {
            StringBuilder result = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '%')
                {
                    result.Append(text[i]);
                    continue;
                }

                int start = i;
                byte first = ReadByte(text, i);
                i += 2;
                if (first < 0x80)
                {
                    char c = (char)first;
                    if (keepEscaped.IndexOf(c) >= 0) result.Append(text, start, 3);
                    else result.Append(c);
                    continue;
                }

                int length = first >= 0xF0 && first < 0xF8 ? 4 : first >= 0xE0 ? 3 : first >= 0xC0 ? 2 : throw Malformed();
                if (first >= 0xF8) throw Malformed();
                byte[] bytes = new byte[length];
                bytes[0] = first;
                for (int b = 1; b < length; b++)
                {
                    i++;
                    if (i >= text.Length || text[i] != '%') throw Malformed();
                    bytes[b] = ReadByte(text, i);
                    if ((bytes[b] & 0xC0) != 0x80) throw Malformed();
                    i += 2;
                }
                try
                {
                    result.Append(new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes));
                }
                catch (DecoderFallbackException)
                {
                    throw Malformed();
                }
            }
            return result.ToString();
        }

        private static byte ReadByte(string text, int percent)
        {
            if (percent + 2 >= text.Length || !Uri.IsHexDigit(text[percent + 1]) || !Uri.IsHexDigit(text[percent + 2])) throw Malformed();
            return Convert.ToByte(text.Substring(percent + 1, 2), 16);
        }

        #region structuredClone

        /// <summary>
        /// <c>structuredClone(value)</c>: a deep copy. Objects, lists, Maps, Sets, dates, regular expressions, errors,
        /// BigInts, ArrayBuffers and typed arrays are copied, keeping shared and circular references; an object's class
        /// isn't kept, so a class instance becomes a plain object of its own properties. Functions and symbols can't
        /// be copied, which is a <c>DataCloneError</c>.
        /// </summary>
        public static NativeFunction StructuredClone { get; } = new NativeFunction("structuredClone", (thisValue, args) =>
            Clone(Arguments.Get(args, 0), new Dictionary<IValue, IValue>(ReferenceEqualityComparer.Instance)));

        private static IValue Clone(IValue value, Dictionary<IValue, IValue> copies)
        {
            switch (value)
            {
                case NullValue or UndefinedValue or BooleanValue or IntegerValue or NumberValue or StringValue or CharacterValue or BigIntValue:
                    return value;
                case SymbolValue:
                    throw CannotClone("Symbol()");
                case IFunction function:
                    throw CannotClone(ValueFormatter.FormatNested(value));
            }

            if (copies.TryGetValue(value, out IValue? copied)) return copied;
            switch (value)
            {
                case ListValue list:
                {
                    ListValue copy = new ListValue(new List<IValue>(list.Items.Count));
                    copies.Add(value, copy);
                    foreach (IValue item in list.Items) copy.Items.Add(Clone(item, copies));
                    return copy;
                }
                case MapValue map:
                {
                    MapValue copy = new MapValue();
                    copies.Add(value, copy);
                    foreach (KeyValuePair<IValue, IValue> entry in map.Entries.ToArray()) copy.Entries[Clone(entry.Key, copies)] = Clone(entry.Value, copies);
                    return copy;
                }
                case SetValue set:
                {
                    SetValue copy = new SetValue();
                    copies.Add(value, copy);
                    foreach (IValue item in set.Items.ToArray()) copy.Add(Clone(item, copies));
                    return copy;
                }
                case DateValue date:
                    return copies[value] = new DateValue(date.Time);
                case RegexValue regex:
                    return copies[value] = new RegexValue(regex.Source, regex.Flags);
                case ErrorValue error:
                {
                    ErrorValue copy = new ErrorValue(error.Name, error.Message);
                    copies.Add(value, copy);
                    return copy;
                }
                case ArrayBufferValue buffer:
                    return copies[value] = new ArrayBufferValue((byte[])buffer.Data.Clone());
                case TypedArrayValue typed:
                {
                    ArrayBufferValue buffer = (ArrayBufferValue)Clone(typed.Buffer, copies);
                    return copies[value] = new TypedArrayValue(typed.Kind, buffer, typed.ByteOffset, typed.Length);
                }
                case DataViewValue view:
                {
                    ArrayBufferValue buffer = (ArrayBufferValue)Clone(view.Buffer, copies);
                    return copies[value] = new DataViewValue(buffer, view.ByteOffset, view.ByteLength);
                }
                case ObjectValue obj:
                {
                    ObjectValue copy = Realm.NewObject();
                    copies.Add(value, copy);
                    foreach (KeyValuePair<IValue, IValue> property in obj.OwnProperties.ToArray())
                        if (property.Key is not SymbolValue) copy.DefineOwn(property.Key, Clone(property.Value, copies));
                    return copy;
                }
                default:
                    throw CannotClone(ValueFormatter.FormatNested(value));
            }
        }

        private static ScriptException CannotClone(string what) =>
            new ScriptException(new ErrorValue("DataCloneError", $"{what} could not be cloned."));

        #endregion
    }

    /// <summary>
    /// <c>new WeakRef(target)</c>: holds an object without keeping it alive. <c>deref()</c> gives the object, or
    /// <c>undefined</c> once the garbage collector has reclaimed it.
    /// </summary>
    public sealed class WeakRefValue : IValue
    {
        private readonly WeakReference<IValue> target;

        internal WeakRefValue(IValue target, IValue? prototype = null)
        {
            this.target = new WeakReference<IValue>(target);
            if (prototype is not null) OwnPropertyStore = new ObjectValue(prototype);
        }

        internal ObjectValue? OwnPropertyStore { get; }

        internal static NativeFunction DerefMethod { get; } = new("deref", (receiver, _) =>
        {
            if (receiver is not WeakRefValue reference)
                throw new ScriptException(new ErrorValue("TypeError", "Expected a WeakRef receiver"));
            if (!reference.target.TryGetTarget(out IValue? value)) return UndefinedValue.Instance;
            if (Realm.Current.IsStandards) EventLoop.Current.KeepObject(value);
            return value;
        });

        public static NativeFunction Constructor { get; } = new NativeFunction("WeakRef", (thisValue, args) =>
            new WeakRefValue(WeakCollections.CheckKey(Arguments.Get(args, 0), "WeakRef"))) { InstanceTest = value => value is WeakRefValue };

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this) : key is StringValue { Value: "deref" } ? DerefMethod
                : key == SymbolValue.ToStringTag ? new StringValue("WeakRef") : UndefinedValue.Instance;
            set
            {
                if (OwnPropertyStore is null) throw new Exception("A WeakRef's properties can't be set");
                if (!OwnPropertyStore.TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot assign a WeakRef property"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "WeakRef {}";
    }

    /// <summary>
    /// <c>new FinalizationRegistry(callback)</c>: <c>register(target, heldValue, unregisterToken?)</c> and
    /// <c>unregister(token)</c>. Standards-mode cleanup runs on the owning agent after collection.
    /// </summary>
    public sealed class FinalizationRegistryValue : IValue
    {
        private readonly List<(WeakReference<IValue> Target, IValue Held, WeakReference<IValue>? Token)> registrations =
            new List<(WeakReference<IValue>, IValue, WeakReference<IValue>?)>();

        internal FinalizationRegistryValue(IFunction callback, IValue? prototype = null)
        {
            Callback = callback;
            if (prototype is not null)
            {
                OwnPropertyStore = new ObjectValue(prototype);
                owner = Realm.Current;
            }
        }

        private readonly Realm? owner;
        private bool tracked;
        internal ObjectValue? OwnPropertyStore { get; }

        public IFunction Callback { get; }

        public static NativeFunction Constructor { get; } = new NativeFunction("FinalizationRegistry", (thisValue, args) =>
            new FinalizationRegistryValue(Arguments.Function(args, 0, "FinalizationRegistry"))) { InstanceTest = value => value is FinalizationRegistryValue };

        internal static NativeFunction RegisterMethod { get; } = new("register", (thisValue, args) =>
        {
            FinalizationRegistryValue registry = This(thisValue, "register");
            IValue target = WeakCollections.CheckKey(Arguments.Get(args, 0), "FinalizationRegistry.register");
            IValue held = Arguments.Get(args, 1);
            if (ReferenceEquals(target, held))
                throw new ScriptException(new ErrorValue("TypeError", "The target and the held value of a registration can't be the same"));
            IValue token = Arguments.Get(args, 2);
            WeakReference<IValue>? tokenReference = token is UndefinedValue ? null : new WeakReference<IValue>(WeakCollections.CheckKey(token, "FinalizationRegistry.register"));
            if (registry.owner is null) registry.registrations.RemoveAll(entry => !entry.Target.TryGetTarget(out _));
            else if (!registry.tracked)
            {
                EventLoop.Current.TrackFinalization(registry);
                registry.tracked = true;
            }
            registry.registrations.Add((new WeakReference<IValue>(target), held, tokenReference));
            return UndefinedValue.Instance;
        }) { Arity = 2 };

        internal static NativeFunction UnregisterMethod { get; } = new("unregister", (thisValue, args) =>
        {
            FinalizationRegistryValue registry = This(thisValue, "unregister");
            IValue token = WeakCollections.CheckKey(Arguments.Get(args, 0), "FinalizationRegistry.unregister");
            int removed = registry.registrations.RemoveAll(entry => entry.Token is not null && entry.Token.TryGetTarget(out IValue? held) && ReferenceEquals(held, token));
            return BooleanValue.From(removed > 0);
        }) { Arity = 1 };

        internal bool HasCollectedRegistrations => registrations.Any(entry => !entry.Target.TryGetTarget(out _));

        internal void Cleanup()
        {
            using IDisposable realm = owner!.Enter();
            while (true)
            {
                int index = registrations.FindIndex(entry => !entry.Target.TryGetTarget(out _));
                if (index < 0) return;
                IValue held = registrations[index].Held;
                registrations.RemoveAt(index);
                Callback.Call(UndefinedValue.Instance, [held]);
            }
        }

        private static FinalizationRegistryValue This(IValue thisValue, string name) => thisValue as FinalizationRegistryValue
            ?? throw new ScriptException(new ErrorValue("TypeError", $"{name} called on something that isn't a FinalizationRegistry"));

        public IValue this[IValue key]
        {
            get => OwnPropertyStore is { } store ? store.Get(key, this) : key switch
            {
                StringValue { Value: "register" } => RegisterMethod,
                StringValue { Value: "unregister" } => UnregisterMethod,
                _ when key == SymbolValue.ToStringTag => new StringValue("FinalizationRegistry"),
                _ => UndefinedValue.Instance,
            };
            set
            {
                if (OwnPropertyStore is null) throw new Exception("A FinalizationRegistry's properties can't be set");
                if (!OwnPropertyStore.TrySet(key, value, this))
                    throw new ScriptException(new ErrorValue("TypeError", "Cannot assign a FinalizationRegistry property"));
            }
        }

        public bool Equals(IValue? other) => ReferenceEquals(this, other);

        public override string ToString() => "FinalizationRegistry {}";
    }
}

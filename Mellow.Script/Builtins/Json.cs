using Mellow.Script.External;
using Mellow.Script.Operators;
using Mellow.Script.Values;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Mellow.Script.Builtins
{
    /// <summary>The <c>JSON</c> global: <c>JSON.parse(text, reviver?)</c> and <c>JSON.stringify(value, replacer?, space?)</c>.</summary>
    public static class Json
    {
        internal static NamespaceValue Create() => new NamespaceValue("JSON", new[]
        {
            new KeyValuePair<string, IValue>("parse", new NativeFunction("parse", (thisValue, args) =>
                Parse(Arguments.Text(args, 0, "undefined"), Arguments.Get(args, 1) as IFunction))),
            new KeyValuePair<string, IValue>("stringify", new NativeFunction("stringify", (thisValue, args) =>
                Stringify(Arguments.Get(args, 0), Arguments.Get(args, 1), Arguments.Get(args, 2)))),
        });

        #region parse

        /// <summary>
        /// Parses strict JSON (as JavaScript's <c>JSON.parse</c> does: double quotes only, no trailing commas or
        /// comments). Whole numbers become <see cref="IntegerValue"/>s when they fit; other numbers, including
        /// <c>1.0</c> and <c>1e2</c>, become <see cref="NumberValue"/>s.
        /// </summary>
        public static IValue Parse(string text, IFunction? reviver = null)
        {
            IValue result;
            try
            {
                using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 1000 });
                result = FromElement(document.RootElement);
            }
            catch (JsonException exception)
            {
                throw new Exception($"Invalid JSON: {exception.Message}");
            }

            if (reviver is null) return result;

            // As in JavaScript, the reviver is called bottom-up, with the root under the key "".
            ObjectValue root = new ObjectValue(UndefinedValue.Instance);
            StringValue rootKey = new StringValue("");
            root[rootKey] = result;
            return Revive(root, rootKey, reviver);
        }

        private static IValue FromElement(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    ObjectValue result = new ObjectValue(UndefinedValue.Instance);
                    foreach (JsonProperty property in element.EnumerateObject())
                        result[new StringValue(property.Name)] = FromElement(property.Value);
                    return result;
                case JsonValueKind.Array:
                    return new ListValue(element.EnumerateArray().Select(FromElement).ToArray());
                case JsonValueKind.String:
                    return new StringValue(element.GetString()!);
                case JsonValueKind.Number:
                    return element.TryGetInt64(out long integer) ? new IntegerValue(integer) : new NumberValue(element.GetDouble());
                case JsonValueKind.True:
                    return BooleanValue.True;
                case JsonValueKind.False:
                    return BooleanValue.False;
                default:
                    return NullValue.Instance;
            }
        }

        private static IValue Revive(IValue holder, IValue key, IFunction reviver)
        {
            IValue value = holder[key];

            if (value is ListValue list)
            {
                for (int i = 0; i < list.Items.Count; i++)
                    list.Items[i] = Revive(list, new IntegerValue(i), reviver);
            }
            else if (value is ObjectValue obj)
            {
                // Setting a property to undefined removes it, as returning undefined from a reviver should.
                foreach (IValue propertyKey in obj.OwnProperties.Select(property => property.Key).ToArray())
                    obj[propertyKey] = Revive(obj, propertyKey, reviver);
            }

            // Keys are passed as strings, as in JavaScript ("0" for the first element of a list).
            return reviver.Call(holder, new[] { (IValue)new StringValue(KeyText(key)), value });
        }

        #endregion

        #region stringify

        /// <summary>
        /// Converts a value to JSON text, as JavaScript's <c>JSON.stringify</c> does. Returns <c>undefined</c> for values
        /// that have no JSON form (undefined and functions).
        /// </summary>
        /// <param name="replacer">A function <c>(key, value)</c> returning the value to write, or a list of the property names to keep.</param>
        /// <param name="space">Indentation: a number of spaces (up to 10), or a string (up to 10 characters).</param>
        public static IValue Stringify(IValue value, IValue? replacer = null, IValue? space = null)
        {
            Writer writer = new Writer(
                replacer as IFunction,
                replacer is ListValue allowed ? allowed.Items.Select(KeyText).ToHashSet() : null,
                Gap(space ?? UndefinedValue.Instance));

            ObjectValue root = new ObjectValue(UndefinedValue.Instance);
            StringValue rootKey = new StringValue("");
            root[rootKey] = value;

            string? json = writer.Write(root, rootKey, value, "");
            return json is null ? UndefinedValue.Instance : new StringValue(json);
        }

        private static string Gap(IValue space) => space switch
        {
            IntegerValue or NumberValue => new string(' ', (int)Math.Clamp(space.AsDouble(), 0, 10)),
            StringValue text => text.Value.Length > 10 ? text.Value[..10] : text.Value,
            _ => "",
        };

        private sealed class Writer
        {
            private readonly IFunction? replacer;
            private readonly HashSet<string>? allowedKeys;
            private readonly string gap;
            // Containers being written, to detect cycles.
            private readonly HashSet<object> inProgress = new HashSet<object>(ReferenceEqualityComparer.Instance);

            public Writer(IFunction? replacer, HashSet<string>? allowedKeys, string gap)
            {
                this.replacer = replacer;
                this.allowedKeys = allowedKeys;
                this.gap = gap;
            }

            /// <summary>Writes <paramref name="value"/> (found at <paramref name="key"/> in <paramref name="holder"/>), or returns null if it has no JSON form.</summary>
            public string? Write(IValue holder, IValue key, IValue value, string indent)
            {
                if (replacer is not null)
                    value = replacer.Call(holder, new[] { (IValue)new StringValue(KeyText(key)), value });

                return Serialize(value, indent);
            }

            private string? Serialize(IValue value, string indent)
            {
                switch (value)
                {
                    case NullValue: return "null";
                    case BooleanValue boolean: return boolean.Value ? "true" : "false";
                    case IntegerValue integer: return integer.Value.ToString(CultureInfo.InvariantCulture);
                    case NumberValue number: return double.IsFinite(number.Value) ? FormatNumber(number.Value) : "null";
                    case StringValue text: return Quote(text.Value);
                    case CharacterValue character: return Quote(character.Value.ToString());
                    case ListValue list: return WriteList(list, indent);
                    // As in JavaScript, a regular expression has no enumerable properties.
                    case RegexValue: return "{}";
                    // As in JavaScript, via toJSON: the ISO string, or null for an invalid date.
                    case DateValue date: return date.IsValid ? Quote(DateValue.FormatIso(date.Time)) : "null";
                    case ObjectValue obj:
                        return WriteObject(obj, indent, obj.OwnProperties.Select(property => (KeyText(property.Key), property.Key)));
                    // As in JavaScript, an error's name, message and cause aren't enumerable; only added properties are written.
                    case ErrorValue error:
                        return WriteObject(error, indent, error.OwnProperties.Select(property => (KeyText(property.Key), property.Key)));
                    case ObjectWrapper wrapper:
                        // .NET objects are converted by System.Text.Json, which handles collections, dates, cycles and
                        // depth limits, then written like any other value so formatting and replacers apply.
                        return Serialize(FromDotNet(wrapper.Instance), indent);
                    default:
                        // undefined, functions and namespaces have no JSON form.
                        return null;
                }
            }

            private string WriteList(ListValue list, string indent)
            {
                Enter(list);
                string inner = indent + gap;
                List<string> items = new List<string>();
                IValue[] elements = list.Items.ToArray();
                for (int i = 0; i < elements.Length; i++)
                    items.Add(Write(list, new IntegerValue(i), elements[i], inner) ?? "null");
                inProgress.Remove(list);
                return Wrap("[", "]", items, indent, inner);
            }

            private string WriteObject(IValue obj, string indent, IEnumerable<(string Name, IValue Key)> keys)
            {
                Enter(obj);
                string inner = indent + gap;
                List<string> properties = new List<string>();
                foreach ((string name, IValue key) in keys.ToArray())
                {
                    if (allowedKeys is not null && !allowedKeys.Contains(name)) continue;
                    string? written = Write(obj, key, obj[key], inner);
                    if (written is not null)
                        properties.Add(Quote(name) + (gap.Length > 0 ? ": " : ":") + written);
                }
                inProgress.Remove(obj);
                return Wrap("{", "}", properties, indent, inner);
            }

            private void Enter(IValue container)
            {
                if (!inProgress.Add(container))
                    throw new Exception("JSON.stringify can't convert a circular structure");
            }

            private static IValue FromDotNet(object instance)
            {
                try
                {
                    return FromElement(JsonSerializer.SerializeToElement(instance, instance.GetType()));
                }
                catch (Exception exception) when (exception is JsonException or NotSupportedException)
                {
                    throw new Exception($"JSON.stringify can't convert {instance.GetType().Name}: {exception.Message}");
                }
            }

            private string Wrap(string open, string close, List<string> parts, string indent, string inner)
            {
                if (parts.Count == 0) return open + close;
                if (gap.Length == 0) return open + string.Join(",", parts) + close;
                return open + "\n" + inner + string.Join(",\n" + inner, parts) + "\n" + indent + close;
            }
        }

        #endregion

        private static string KeyText(IValue key) => key switch
        {
            StringValue text => text.Value,
            IntegerValue integer => integer.Value.ToString(CultureInfo.InvariantCulture),
            NumberValue number => FormatNumber(number.Value),
            _ => key.AsString(),
        };

        /// <summary>Quotes a string as JSON does: <c>"</c>, <c>\</c> and control characters are escaped, everything else is kept.</summary>
        internal static string Quote(string text)
        {
            StringBuilder result = new StringBuilder(text.Length + 2);
            result.Append('"');
            for (int i = 0; i < text.Length; i++)
            {
                char character = text[i];
                switch (character)
                {
                    case '"': result.Append("\\\""); break;
                    case '\\': result.Append("\\\\"); break;
                    case '\b': result.Append("\\b"); break;
                    case '\f': result.Append("\\f"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        bool loneSurrogate =
                            (char.IsHighSurrogate(character) && (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))) ||
                            (char.IsLowSurrogate(character) && (i == 0 || !char.IsHighSurrogate(text[i - 1])));
                        if (character < ' ' || loneSurrogate)
                            result.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            result.Append(character);
                        break;
                }
            }
            result.Append('"');
            return result.ToString();
        }

        /// <summary>
        /// Formats a finite number the way JavaScript does: the shortest digits that round-trip, written out in full
        /// between 1e-7 and 1e21 (<c>0.000001</c>, <c>100000000000000000000</c>) and in exponent form outside that
        /// range (<c>1e-7</c>, <c>1e+21</c>).
        /// </summary>
        internal static string FormatNumber(double value)
        {
            if (value == 0) return "0";

            string sign = value < 0 ? "-" : "";
            // "R" gives the shortest round-trip digits, e.g. "1.5E-07", "0.0001", "123.45" or "1E+21".
            string text = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
            int exponent = 0;
            int e = text.IndexOfAny(new[] { 'E', 'e' });
            if (e >= 0)
            {
                exponent = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture);
                text = text[..e];
            }

            int dot = text.IndexOf('.');
            string integerPart = dot < 0 ? text : text[..dot];
            string digits = integerPart + (dot < 0 ? "" : text[(dot + 1)..]);
            // value = 0.digits × 10^n
            int n = integerPart.Length + exponent;

            int leadingZeros = 0;
            while (leadingZeros < digits.Length - 1 && digits[leadingZeros] == '0') leadingZeros++;
            digits = digits[leadingZeros..].TrimEnd('0');
            n -= leadingZeros;
            int k = digits.Length;

            // The rules of JavaScript's Number::toString.
            if (k <= n && n <= 21) return sign + digits + new string('0', n - k);
            if (0 < n && n <= 21) return sign + digits[..n] + "." + digits[n..];
            if (-6 < n && n <= 0) return sign + "0." + new string('0', -n) + digits;

            int exponentValue = n - 1;
            string exponentText = (exponentValue >= 0 ? "+" : "-") + Math.Abs(exponentValue).ToString(CultureInfo.InvariantCulture);
            return sign + digits[..1] + (k > 1 ? "." + digits[1..] : "") + "e" + exponentText;
        }
    }
}

using System.Globalization;
using System.Text;
using System.Text.Json;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Runtime;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal static class StandardsJson
{
    private static readonly StringValue rootKey = new("");
    private static readonly StringValue lengthKey = new("length");
    private static readonly StringValue toJsonKey = new("toJSON");

    internal static ObjectValue Create(Realm realm)
    {
        ObjectValue json = new(realm.ObjectPrototype);
        json.DefineDataProperty(SymbolValue.ToStringTag, new StringValue("JSON"), false, false, true);
        Add("parse", 2, args => Parse(Arguments.Get(args, 0).AsString(), Arguments.Get(args, 1) as IFunction));
        Add("stringify", 3, args => Stringify(Arguments.Get(args, 0), Arguments.Get(args, 1), Arguments.Get(args, 2)));
        Add("rawJSON", 1, args => Raw(Arguments.Get(args, 0).AsString()));
        Add("isRawJSON", 1, args => BooleanValue.From(Arguments.Get(args, 0) is RawJson));
        return json;

        void Add(string name, int arity, Func<IReadOnlyList<IValue>, IValue> call)
        {
            NativeFunction method = new(name, (_, args) => call(args)) { Arity = arity };
            json.DefineOwn(new StringValue(name), method.InRealm(realm), enumerable: false);
        }
    }

    private sealed class RawJson : ObjectValue
    {
        internal RawJson(string source) : base(NullValue.Instance)
        {
            Source = source;
            DefineDataProperty(new StringValue("rawJSON"), new StringValue(source), false, true, false);
            PreventExtensions();
        }

        internal string Source { get; }
    }

    private static IValue Raw(string source)
    {
        if (source.Length == 0 || IsJsonWhitespace(source[0]) || IsJsonWhitespace(source[^1]))
            throw EnvironmentRecord.Error("SyntaxError", "Invalid whitespace in raw JSON");
        if (PropertyAccess.IsObject(new ParseSource(source).Read().Value))
            throw EnvironmentRecord.Error("SyntaxError", "Raw JSON requires primitive JSON text");
        return new RawJson(source);
    }

    private static bool IsJsonWhitespace(char value) => value is ' ' or '\t' or '\r' or '\n';

    private static IValue Parse(string source, IFunction? reviver)
    {
        ParsedValue parsed = new ParseSource(source).Read();
        if (reviver is null) return parsed.Value;
        ObjectValue root = Realm.NewObject();
        root.DefineOwn(rootKey, parsed.Value);
        return Revive(root, rootKey, reviver, parsed);
    }

    private sealed record ParsedValue(IValue Value, string? Source = null, Dictionary<IValue, ParsedValue>? Children = null);

    private sealed class ParseSource
    {
        private readonly string original;
        private readonly byte[] bytes;
        private readonly Dictionary<int, int>? sourceOffsets;

        internal ParseSource(string original)
        {
            this.original = original;
            int firstLone = FirstLoneSurrogate(original);
            if (firstLone < 0)
            {
                bytes = Encoding.UTF8.GetBytes(original);
                return;
            }

            // UTF-8 cannot encode lone UTF-16 code units. Escape them for the reader while preserving their source spans.
            sourceOffsets = [];
            StringBuilder escaped = new(original.Length);
            int offset = 0;
            for (int i = 0; i < original.Length;)
            {
                sourceOffsets[offset] = i;
                if (Rune.TryGetRuneAt(original, i, out Rune rune))
                {
                    escaped.Append(original.AsSpan(i, rune.Utf16SequenceLength));
                    i += rune.Utf16SequenceLength;
                    offset += rune.Utf8SequenceLength;
                }
                else
                {
                    int slash = i;
                    while (slash > 0 && original[slash - 1] == '\\') slash--;
                    if ((i - slash) % 2 != 0) throw EnvironmentRecord.Error("SyntaxError", "Invalid JSON escape");
                    escaped.Append("\\u").Append(((int)original[i++]).ToString("x4", CultureInfo.InvariantCulture));
                    offset += 6;
                }
            }
            sourceOffsets[offset] = original.Length;
            bytes = Encoding.UTF8.GetBytes(escaped.ToString());
        }

        internal ParsedValue Read()
        {
            Utf8JsonReader reader = new(bytes, new JsonReaderOptions { MaxDepth = 1000 });
            try
            {
                if (!reader.Read()) throw new JsonException("Expected a JSON value");
                ParsedValue value = ReadValue(ref reader);
                if (reader.Read()) throw new JsonException("Unexpected token after JSON value");
                return value;
            }
            catch (JsonException error)
            {
                throw EnvironmentRecord.Error("SyntaxError", error.Message);
            }
        }

        private ParsedValue ReadValue(ref Utf8JsonReader reader)
        {
            if (reader.TokenType == JsonTokenType.StartObject)
            {
                ObjectValue result = Realm.NewObject();
                Dictionary<IValue, ParsedValue> members = [];
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    StringValue key = new(ReadString(ref reader));
                    if (!reader.Read()) throw new JsonException("Expected a JSON property value");
                    ParsedValue member = ReadValue(ref reader);
                    result.DefineOwn(key, member.Value);
                    members[key] = member;
                }
                return new(result, Children: members);
            }
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                ListValue result = new();
                Dictionary<IValue, ParsedValue> elements = [];
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    StringValue key = Index(result.Items.Count);
                    ParsedValue element = ReadValue(ref reader);
                    result.Items.Add(element.Value);
                    elements.Add(key, element);
                }
                return new(result, Children: elements);
            }

            IValue value = reader.TokenType switch
            {
                JsonTokenType.String => new StringValue(ReadString(ref reader)),
                JsonTokenType.Number => Operations.FromDouble(reader.GetDouble()),
                JsonTokenType.True => BooleanValue.True,
                JsonTokenType.False => BooleanValue.False,
                JsonTokenType.Null => NullValue.Instance,
                _ => throw new JsonException("Expected a primitive JSON value"),
            };
            int start = checked((int)reader.TokenStartIndex);
            int end = checked((int)reader.BytesConsumed);
            string source = sourceOffsets is null
                ? Encoding.UTF8.GetString(bytes.AsSpan(start, end - start))
                : original[sourceOffsets[start]..sourceOffsets[end]];
            return new(value, source);
        }

        private static int FirstLoneSurrogate(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (!char.IsSurrogate(text[i])) continue;
                if (!char.IsSurrogatePair(text, i)) return i;
                i++;
            }
            return -1;
        }

        private static string ReadString(ref Utf8JsonReader reader)
        {
            string encoded = Encoding.UTF8.GetString(reader.ValueSpan);
            if (!reader.ValueIsEscaped) return encoded;
            StringBuilder decoded = new(encoded.Length);
            for (int i = 0; i < encoded.Length; i++)
            {
                char c = encoded[i];
                if (c != '\\')
                {
                    decoded.Append(c);
                    continue;
                }
                char escape = encoded[++i];
                if (escape == 'u')
                {
                    decoded.Append((char)ushort.Parse(encoded.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                }
                else decoded.Append(escape switch { 'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t', _ => escape });
            }
            return decoded.ToString();
        }
    }

    private static IValue Revive(IValue holder, StringValue key, IFunction reviver, ParsedValue? parsed)
    {
        IValue value = PropertyAccess.Get(holder, key, holder);
        if (parsed is not null && !Operations.SameValue(value, parsed.Value)) parsed = null;
        if (PropertyAccess.IsObject(value))
        {
            if (Globals.IsArray(value))
            {
                long length = Length(value);
                for (long i = 0; i < length; i++) Visit(Index(i));
            }
            else
            {
                foreach (StringValue name in ObjectOperations.EnumerableOwnKeys(value, stringsOnly: true).Cast<StringValue>().ToArray())
                    Visit(name);
            }
        }

        ObjectValue context = Realm.NewObject();
        if (parsed?.Source is string source) context.DefineOwn(new StringValue("source"), new StringValue(source));
        return reviver.Call(holder, [key, value, context]);

        void Visit(StringValue name)
        {
            ParsedValue? child = null;
            parsed?.Children?.TryGetValue(name, out child);
            IValue revived = Revive(value, name, reviver, child);
            if (revived is UndefinedValue) ObjectOperations.Delete(value, name);
            else ObjectOperations.Define(value, name, new PropertyDescriptor(true, true, revived, true), throwing: false);
        }
    }

    private static IValue Stringify(IValue value, IValue replacer, IValue space)
    {
        Serializer serializer = new(replacer, space);
        ObjectValue root = Realm.NewObject();
        root.DefineOwn(rootKey, value);
        string? result = serializer.WriteProperty(root, rootKey, "");
        return result is null ? UndefinedValue.Instance : new StringValue(result);
    }

    private static StringValue Index(long index) => new(index.ToString(CultureInfo.InvariantCulture));

    private static long Length(IValue array) => (long)Math.Clamp(
        Operations.ToIntegerOrInfinity(PropertyAccess.Get(array, lengthKey, array)), 0, 9_007_199_254_740_991d);

    private sealed class Serializer
    {
        private readonly IFunction? replacer;
        private readonly IReadOnlyList<StringValue>? propertyList;
        private readonly string gap;
        private readonly HashSet<IValue> stack = new(ReferenceEqualityComparer.Instance);

        internal Serializer(IValue replace, IValue space)
        {
            replacer = replace as IFunction;
            if (replacer is null && PropertyAccess.IsObject(replace) && Globals.IsArray(replace))
            {
                List<StringValue> names = [];
                HashSet<string> seen = new(StringComparer.Ordinal);
                long length = Length(replace);
                for (long i = 0; i < length; i++)
                {
                    IValue item = PropertyAccess.Get(replace, Index(i), replace);
                    if (PrimitiveObject.Unwrap(item) is not (StringValue or CharacterValue or IntegerValue or NumberValue)) continue;
                    string name = item.AsString();
                    if (seen.Add(name)) names.Add(new StringValue(name));
                }
                propertyList = names;
            }

            gap = PrimitiveObject.Unwrap(space) switch
            {
                IntegerValue or NumberValue => new string(' ', (int)Math.Clamp(Operations.ToIntegerOrInfinity(space), 0, 10)),
                StringValue or CharacterValue => Clip(space.AsString()),
                _ => "",
            };

            static string Clip(string text) => text[..Math.Min(text.Length, 10)];
        }

        internal string? WriteProperty(IValue holder, StringValue key, string indent)
        {
            IValue value = PropertyAccess.Get(holder, key, holder);
            if ((PropertyAccess.IsObject(value) || value is BigIntValue) &&
                PropertyAccess.Get(value, toJsonKey, value) is IFunction toJson)
                value = toJson.Call(value, [key]);
            if (replacer is not null) value = replacer.Call(holder, [key, value]);
            if (value is PrimitiveObject primitive)
            {
                value = primitive.Value switch
                {
                    IntegerValue or NumberValue => Operations.ToArithmetic(primitive),
                    StringValue or CharacterValue => new StringValue(primitive.AsString()),
                    BooleanValue or BigIntValue => primitive.Value,
                    _ => value,
                };
            }

            return value switch
            {
                RawJson raw => raw.Source,
                NullValue => "null",
                BooleanValue boolean => boolean.Value ? "true" : "false",
                StringValue text => Json.Quote(text.Value),
                CharacterValue character => Json.Quote(character.Value.ToString()),
                IntegerValue or NumberValue => double.IsFinite(value.AsDouble()) ? Json.FormatNumber(value.AsDouble()) : "null",
                BigIntValue => throw EnvironmentRecord.Error("TypeError", "Cannot serialize a BigInt"),
                IFunction => null,
                _ => PropertyAccess.IsObject(value) ? WriteContainer(value, indent) : null,
            };
        }

        private string WriteContainer(IValue value, string indent)
        {
            if (!stack.Add(value)) throw EnvironmentRecord.Error("TypeError", "Cannot serialize a circular structure");
            try
            {
                bool array = Globals.IsArray(value);
                List<string> parts = [];
                string inner = indent + gap;
                if (array)
                {
                    long length = Length(value);
                    for (long i = 0; i < length; i++) parts.Add(WriteProperty(value, Index(i), inner) ?? "null");
                }
                else
                {
                    IReadOnlyList<StringValue> keys = propertyList ?? ObjectOperations.EnumerableOwnKeys(value, stringsOnly: true)
                        .Cast<StringValue>().ToArray();
                    foreach (StringValue key in keys)
                        if (WriteProperty(value, key, inner) is string property)
                            parts.Add(Operations.Concat(Json.Quote(key.Value) + (gap.Length == 0 ? ":" : ": "), property));
                }
                return Json.Wrap(array ? "[" : "{", array ? "]" : "}", parts, indent, inner, gap);
            }
            finally { stack.Remove(value); }
        }
    }
}

using System.Runtime.InteropServices;
using Mellow.EcmaScript.Operators;
using Mellow.EcmaScript.Values;

namespace Mellow.EcmaScript.Builtins;

internal static class Uint8ArrayMethods
{
    private static ReadOnlySpan<byte> Bytes(TypedArrayValue array) =>
        array.Buffer.IsShared ? array.Buffer.ReadBytes(array.ViewOffset, array.Length) :
            array.Buffer.Data.AsSpan(array.ViewOffset, array.Length);

    private const string base64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    private const string base64Url = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    internal static void Initialize(Realm realm, NativeFunction constructor, ObjectValue prototype)
    {
        ObjectValue properties = realm.NativeProperties(constructor);
        Add(properties, "fromHex", 1, (_, args) => Create(DecodeHex(Text(args), int.MaxValue)));
        Add(properties, "fromBase64", 1, (_, args) =>
        {
            string text = Text(args);
            (string alphabet, ChunkHandling handling) = DecodeOptions(Arguments.Get(args, 1));
            return Create(DecodeBase64(text, alphabet, handling, int.MaxValue));
        });
        Add(prototype, "setFromHex", 1, (receiver, args) =>
        {
            TypedArrayValue array = RequireUint8Array(receiver);
            string text = Text(args);
            array.Validate();
            return Store(array, DecodeHex(text, array.Length));
        });
        Add(prototype, "setFromBase64", 1, (receiver, args) =>
        {
            TypedArrayValue array = RequireUint8Array(receiver);
            string text = Text(args);
            (string alphabet, ChunkHandling handling) = DecodeOptions(Arguments.Get(args, 1));
            array.Validate();
            return Store(array, DecodeBase64(text, alphabet, handling, array.Length));
        });
        Add(prototype, "toHex", 0, (receiver, _) =>
        {
            TypedArrayValue array = RequireUint8Array(receiver);
            lock (array.Buffer.SyncRoot)
            {
                array.Validate();
                return new StringValue(Convert.ToHexStringLower(Bytes(array)));
            }
        });
        Add(prototype, "toBase64", 0, (receiver, args) =>
        {
            TypedArrayValue array = RequireUint8Array(receiver);
            IValue options = Options(Arguments.Get(args, 0));
            string alphabet = Alphabet(options);
            bool omitPadding = Option(options, "omitPadding").AsBool();
            string encoded;
            lock (array.Buffer.SyncRoot)
            {
                array.Validate();
                encoded = Convert.ToBase64String(Bytes(array));
            }
            if (omitPadding) encoded = encoded.TrimEnd('=');
            if (alphabet == base64Url) encoded = encoded.Replace('+', '-').Replace('/', '_');
            return new StringValue(encoded);
        });

        void Add(ObjectValue target, string name, int arity, Func<IValue, IReadOnlyList<IValue>, IValue> invoke) =>
            target.DefineOwn(new StringValue(name), new NativeFunction(name, invoke) { Arity = arity }.InRealm(realm), enumerable: false);
    }

    private static string Text(IReadOnlyList<IValue> args) => Arguments.Get(args, 0) switch
    {
        StringValue text => text.Value,
        CharacterValue character => character.Value.ToString(),
        _ => throw BinaryData.TypeError("The input must be a string"),
    };

    private static TypedArrayValue RequireUint8Array(IValue value) => value is TypedArrayValue { Kind: TypedArrayKind.Uint8 } array
        ? array : throw BinaryData.TypeError("The receiver must be a Uint8Array");

    private static IValue Options(IValue value) => value is UndefinedValue || PropertyAccess.IsObject(value)
        ? value : throw BinaryData.TypeError("Options must be an object");

    private static IValue Option(IValue options, string name) => options is UndefinedValue
        ? UndefinedValue.Instance : PropertyAccess.Get(options, new StringValue(name), options);

    private static string Alphabet(IValue options) => Option(options, "alphabet") switch
    {
        UndefinedValue or StringValue { Value: "base64" } => base64,
        StringValue { Value: "base64url" } => base64Url,
        _ => throw BinaryData.TypeError("Invalid Base64 alphabet"),
    };

    private static (string Alphabet, ChunkHandling Handling) DecodeOptions(IValue value)
    {
        IValue options = Options(value);
        string alphabet = Alphabet(options);
        ChunkHandling handling = Option(options, "lastChunkHandling") switch
        {
            UndefinedValue or StringValue { Value: "loose" } => ChunkHandling.Loose,
            StringValue { Value: "strict" } => ChunkHandling.Strict,
            StringValue { Value: "stop-before-partial" } => ChunkHandling.StopBeforePartial,
            _ => throw BinaryData.TypeError("Invalid Base64 last chunk handling"),
        };
        return (alphabet, handling);
    }

    private static TypedArrayValue Create(Decoded decoded)
    {
        decoded.CheckError();
        TypedArrayValue array = new(TypedArrayKind.Uint8, decoded.Bytes.Count);
        decoded.Bytes.CopyTo(array.Buffer.Data);
        return array;
    }

    private static ObjectValue Store(TypedArrayValue array, Decoded decoded)
    {
        lock (array.Buffer.SyncRoot) array.Buffer.WriteBytes(array.ViewOffset, CollectionsMarshal.AsSpan(decoded.Bytes));
        decoded.CheckError();
        ObjectValue result = Realm.NewObject();
        result.DefineOwn(new StringValue("read"), new IntegerValue(decoded.Read));
        result.DefineOwn(new StringValue("written"), new IntegerValue(decoded.Bytes.Count));
        return result;
    }

    private static Decoded DecodeHex(string text, int capacity)
    {
        List<byte> bytes = new(Math.Min(text.Length / 2, capacity));
        if (text.Length % 2 != 0) return new Decoded(bytes, 0, HasError: true);
        int read = 0;
        while (read < text.Length && bytes.Count < capacity)
        {
            int high = HexDigit(text[read]);
            int low = HexDigit(text[read + 1]);
            if (high < 0 || low < 0) return new Decoded(bytes, read, HasError: true);
            bytes.Add((byte)(high * 16 + low));
            read += 2;
        }
        return new Decoded(bytes, read);
    }

    private static int HexDigit(char character) => character switch
    {
        >= '0' and <= '9' => character - '0',
        >= 'a' and <= 'f' => 10 + character - 'a',
        >= 'A' and <= 'F' => 10 + character - 'A',
        _ => -1,
    };

    private static Decoded DecodeBase64(string text, string alphabet, ChunkHandling handling, int capacity)
    {
        List<byte> bytes = [];
        int read = 0;
        int index = 0;
        int digits = 0;
        int bits = 0;
        while (bytes.Count < capacity)
        {
            index = SkipWhitespace(text, index);
            if (index == text.Length)
            {
                if (digits == 0) return new Decoded(bytes, index);
                if (handling == ChunkHandling.StopBeforePartial) return new Decoded(bytes, read);
                if (digits == 1 || handling == ChunkHandling.Strict) return new Decoded(bytes, read, HasError: true);
                AppendFinal();
                return new Decoded(bytes, index);
            }
            char character = text[index++];
            if (character == '=')
            {
                if (digits < 2) return new Decoded(bytes, read, HasError: true);
                index = SkipWhitespace(text, index);
                if (digits == 2)
                {
                    if (index == text.Length) return new Decoded(bytes, read, handling != ChunkHandling.StopBeforePartial);
                    if (text[index] == '=') index = SkipWhitespace(text, index + 1);
                }
                int extraMask = digits == 2 ? 15 : 3;
                if (index != text.Length || handling == ChunkHandling.Strict && (bits & extraMask) != 0)
                    return new Decoded(bytes, read, HasError: true);
                AppendFinal();
                return new Decoded(bytes, index);
            }
            int digit = alphabet.IndexOf(character);
            if (digit < 0) return new Decoded(bytes, read, HasError: true);
            if (capacity - bytes.Count == digits - 1) return new Decoded(bytes, read);
            bits = (bits << 6) | digit;
            if (++digits != 4) continue;
            bytes.Add((byte)(bits >> 16));
            bytes.Add((byte)(bits >> 8));
            bytes.Add((byte)bits);
            digits = 0;
            bits = 0;
            read = index;
        }
        return new Decoded(bytes, read);

        void AppendFinal()
        {
            if (digits == 2) bytes.Add((byte)(bits >> 4));
            else
            {
                bytes.Add((byte)(bits >> 10));
                bytes.Add((byte)(bits >> 2));
            }
        }
    }

    private static int SkipWhitespace(string text, int index)
    {
        while (index < text.Length && text[index] is ' ' or '\t' or '\n' or '\r' or '\f') index++;
        return index;
    }

    private enum ChunkHandling { Loose, Strict, StopBeforePartial }

    private readonly record struct Decoded(List<byte> Bytes, int Read, bool HasError = false)
    {
        public void CheckError()
        {
            if (HasError) throw new ScriptException(new ErrorValue("SyntaxError", "Invalid input encoding"));
        }
    }
}
